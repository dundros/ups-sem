/* server.c - síťová vrstva, lobby, místnosti a herní protokol serveru Lodě.
 *
 * Paralelizace: jediné vlákno + poll(). Všechny sockety jsou neblokující,
 * takže se místnosti navzájem nemohou zablokovat a nevznikají deadlocky.
 *
 * Hráč (struktura Client) přežívá krátkodobý výpadek spojení: při ztrátě
 * socketu zůstane v místnosti ve stavu "grace" (fd < 0) po dobu grace_timeout.
 * Po opětovném připojení se stejnou přezdívkou (HELLO) se mu obnoví stav.
 */
#define _GNU_SOURCE
#include "server.h"
#include "proto.h"
#include "game.h"
#include "log.h"

#include <arpa/inet.h>
#include <errno.h>
#include <fcntl.h>
#include <netinet/in.h>
#include <netinet/tcp.h>
#include <poll.h>
#include <signal.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <time.h>
#include <unistd.h>

#define MAX_INVALID   3          /* po tolika nevalidních zprávách se klient odpojí */
#define OUT_CAP       (64 * 1024) /* max. velikost odchozí fronty jednoho klienta */
#define HELLO_TIMEOUT 10         /* s na odeslání HELLO po připojení */

/* Chybové kódy protokolu */
#define E_SYNTAX      1
#define E_UNKNOWN     2
#define E_BADARG      3
#define E_BADSTATE    4
#define E_NICKTAKEN   5
#define E_NICKINVALID 6
#define E_ROOMFULL    7
#define E_NOROOM      8
#define E_BADPLACE    9
#define E_NOTTURN     10
#define E_ALREADY     11
#define E_PAUSED      12
#define E_FULL        20
#define E_TOOMANY     30

typedef enum { C_FREE = 0, C_NEW, C_LOBBY, C_ROOM } CState;
typedef enum { R_WAITING, R_PLACING, R_PLAYING } Phase;

typedef struct {
    CState state;
    int    fd;                     /* -1 = bez spojení (grace) */
    char   nick[MAX_NICK + 1];
    char   addr[48];
    char   in[MAX_LINE + 1];       /* rozpracovaný řádek */
    int    inlen;
    char  *out;                    /* fronta odchozích dat */
    size_t outlen, outcap;
    long   last_rx;                /* čas posledních přijatých dat */
    long   since;                  /* čas připojení / ztráty spojení */
    int    invalid;                /* počítadlo nevalidních zpráv */
    int    room;                   /* index místnosti nebo -1 */
    int    slot;                   /* 0/1 v místnosti */
    int    kill;                   /* 1 = odpojit v nejbližším průchodu */
} Client;

typedef struct {
    int     id;                    /* 1..max_rooms */
    Phase   phase;
    Client *p[2];
    Board   b[2];                  /* b[i] = flotila hráče i */
    int     turn;                  /* index hráče na tahu */
} Room;

static Config  cfg;
static Client *clients;
static int     ncl;
static Room   *rooms;
static int     lfd = -1;
static volatile sig_atomic_t running = 1;

/* ---------- pomocné funkce ---------- */

/* monotonic, aby to neovlivnila změna systémového času */
static long now_sec(void)
{
    struct timespec ts;
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (long)ts.tv_sec;
}

static const char *client_name(const Client *c)
{
    return c->nick[0] ? c->nick : c->addr;
}

static int room_count(const Room *r)
{
    return (r->p[0] != NULL) + (r->p[1] != NULL);
}

static void room_reset(Room *r)
{
    r->phase = R_WAITING;
    r->p[0] = r->p[1] = NULL;
    r->turn = 0;
    board_reset(&r->b[0]);
    board_reset(&r->b[1]);
}

static void free_client(Client *c)
{
    if (c->state == C_FREE)
        return;
    free(c->out);
    memset(c, 0, sizeof *c);
    c->fd = -1;
    c->room = -1;
    c->state = C_FREE;
}

/* ---------- odesílání ---------- */

/* pošle, co se dá; zbytek zůstane ve frontě a dopošle se přes POLLOUT */
static void flush_client(Client *c)
{
    while (c->fd >= 0 && c->outlen > 0) {
        ssize_t n = send(c->fd, c->out, c->outlen, MSG_NOSIGNAL);
        if (n > 0) {
            memmove(c->out, c->out + n, c->outlen - (size_t)n);
            c->outlen -= (size_t)n;
        } else if (n < 0 && (errno == EAGAIN || errno == EWOULDBLOCK)) {
            break;
        } else if (n < 0 && errno == EINTR) {
            continue;
        } else {
            c->kill = 1;
            break;
        }
    }
}

/* Odešle řádek "LODE <fmt>\n". U klienta bez spojení nedělá nic. */
static void sendf(Client *c, const char *fmt, ...) __attribute__((format(printf, 2, 3)));
static void sendf(Client *c, const char *fmt, ...)
{
    char line[MAX_LINE + 16];
    if (c->fd < 0)
        return;
    int n = snprintf(line, sizeof line, "%s ", PROTO_MAGIC);
    va_list ap;
    va_start(ap, fmt);
    int m = vsnprintf(line + n, sizeof line - (size_t)n - 2, fmt, ap);
    va_end(ap);
    if (m < 0 || (size_t)(n + m) >= sizeof line - 2) {
        LOGE("odchozí zpráva je příliš dlouhá, zahazuji");
        return;
    }
    n += m;
    line[n++] = '\n';

    if (cfg.verbose)
        LOGI("-> %s: %.*s", client_name(c), n - 1, line);

    /* klient nečte a fronta roste, radši ho odpojit než si nechat sežrat paměť */
    if (c->outlen + (size_t)n > OUT_CAP) {
        LOGW("%s: přetekla odchozí fronta, odpojuji", client_name(c));
        c->kill = 1;
        return;
    }
    if (c->outlen + (size_t)n > c->outcap) {
        size_t ncap = c->outcap ? c->outcap * 2 : 1024;
        while (ncap < c->outlen + (size_t)n)
            ncap *= 2;
        char *p = realloc(c->out, ncap);
        if (!p) {
            c->kill = 1;
            return;
        }
        c->out = p;
        c->outcap = ncap;
    }
    memcpy(c->out + c->outlen, line, (size_t)n);
    c->outlen += (size_t)n;
    flush_client(c);
}

/* Chyba, která se nepočítá mezi nevalidní zprávy (běžná souběžnost). */
static void err(Client *c, int code, const char *name)
{
    sendf(c, "ERR %d %s", code, name);
}

/* Nevalidní zpráva: odpověď + počítadlo; po MAX_INVALID odpojení. */
static void bad(Client *c, int code, const char *name)
{
    sendf(c, "ERR %d %s", code, name);
    c->invalid++;
    LOGW("%s: nevalidní zpráva (%s), počítadlo %d/%d", client_name(c), name, c->invalid, MAX_INVALID);
    if (c->invalid >= MAX_INVALID) {
        sendf(c, "ERR %d TOO_MANY_ERRORS", E_TOOMANY);
        c->kill = 1;
    }
}

/* ---------- místnosti a hra ---------- */

static void gameover(Room *r, Client *winner, const char *reason)
{
    char wn[MAX_NICK + 1];
    snprintf(wn, sizeof wn, "%s", winner->nick);
    LOGI("místnost %d: konec hry, vítěz %s (%s)", r->id, wn, reason);
    /* room_reset smaže p[], proto si oba hráče uložím předem */
    Client *pl[2] = { r->p[0], r->p[1] };
    room_reset(r);
    for (int i = 0; i < 2; i++) {
        Client *p = pl[i];
        if (!p)
            continue;
        sendf(p, "GAMEOVER %s %s", wn, reason);
        p->state = C_LOBBY;
        p->room = -1;
        if (p->fd < 0)
            free_client(p);        /* nedostupný hráč už nemá kam se vrátit */
    }
}

/* Hráč opouští místnost (dobrovolně, výpadkem nebo odpojením). */
static void leave_room(Client *c, int timeout)
{
    if (c->room < 0)
        return;
    Room *r = &rooms[c->room];
    int slot = c->slot;
    Client *o = r->p[1 - slot];

    if (r->phase == R_PLAYING && o) {
        gameover(r, o, timeout ? "TIMEOUT" : "FORFEIT");
        return;
    }
    LOGI("místnost %d: hráč %s odešel", r->id, c->nick);
    r->p[slot] = NULL;
    c->room = -1;
    r->phase = R_WAITING;
    board_reset(&r->b[0]);
    board_reset(&r->b[1]);
    if (o) {
        r->p[0] = o;               /* zbývající hráč je vždy ve slotu 0 */
        r->p[1] = NULL;
        o->slot = 0;
        sendf(o, "OPP_LEFT");
    }
}

/* hra začne, až mají flotilu oba a oba jsou připojení */
static void try_start(Room *r)
{
    if (r->phase != R_PLACING || !r->p[0] || !r->p[1])
        return;
    if (r->p[0]->fd < 0 || r->p[1]->fd < 0)
        return;
    if (!r->b[0].placed || !r->b[1].placed)
        return;
    r->phase = R_PLAYING;
    r->turn = 0;
    LOGI("místnost %d: začíná hra %s vs %s", r->id, r->p[0]->nick, r->p[1]->nick);
    sendf(r->p[0], "START %s", r->p[0]->nick);
    sendf(r->p[1], "START %s", r->p[0]->nick);
}

/* stav pro vracejícího se hráče: SNAP a obě desky (soupeřova jen s tím, co o ní hráč ví) */
static void send_snapshot(Client *c, Room *r)
{
    static const char *ph[] = { "WAITING", "PLACING", "PLAYING" };
    Board *mine = &r->b[c->slot], *theirs = &r->b[1 - c->slot];
    Client *o = r->p[1 - c->slot];
    const char *turn = (r->phase == R_PLAYING && r->p[r->turn]) ? r->p[r->turn]->nick : "-";

    sendf(c, "SNAP %d %s %s %d %d %s", r->id, ph[r->phase], o ? o->nick : "-",
          (o && o->fd >= 0) ? 1 : 0, mine->placed, turn);

    char own[CELLS + 1], en[CELLS + 1];
    for (int i = 0; i < CELLS; i++) {
        int id = mine->cell[i], s = mine->shot[i];
        if (id >= 0)
            own[i] = s == SHOT_NONE ? 'S' : (s == SHOT_SUNK ? '#' : 'X');
        else
            own[i] = s == SHOT_MISS ? 'o' : '.';
        int t = theirs->shot[i];
        en[i] = t == SHOT_MISS ? 'o' : (t == SHOT_HIT ? 'X' : (t == SHOT_SUNK ? '#' : '.'));
    }
    own[CELLS] = en[CELLS] = '\0';
    sendf(c, "SYNC_OWN %s", own);
    sendf(c, "SYNC_ENEMY %s", en);
    sendf(c, "SYNC_END");
}

/* ---------- správa klientů ---------- */

static int count_players(void)
{
    int n = 0;
    for (int i = 0; i < ncl; i++)
        if (clients[i].state == C_LOBBY || clients[i].state == C_ROOM)
            n++;
    return n;
}

static Client *find_by_nick(const char *nick, const Client *except)
{
    for (int i = 0; i < ncl; i++) {
        Client *c = &clients[i];
        if (c != except && (c->state == C_LOBBY || c->state == C_ROOM) && strcmp(c->nick, nick) == 0)
            return c;
    }
    return NULL;
}

/* Úplné odebrání hráče ze serveru (včetně opuštění místnosti). */
static void remove_client(Client *c, int timeout)
{
    if (c->state == C_FREE)
        return;
    LOGI("odebírám klienta %s", client_name(c));
    if (c->state == C_ROOM)
        leave_room(c, timeout);
    if (c->fd >= 0)
        close(c->fd);
    c->fd = -1;
    free_client(c);
}

/* Ztráta spojení: hráč ve hře čeká ve stavu grace, ostatní jsou odebráni. */
static void client_lost(Client *c, const char *why)
{
    LOGW("%s: spojení ztraceno (%s)", client_name(c), why);
    if (c->fd >= 0)
        close(c->fd);
    c->fd = -1;
    c->inlen = 0;
    c->outlen = 0;
    c->kill = 0;
    if (c->state == C_ROOM) {
        c->since = now_sec();
        Room *r = &rooms[c->room];
        Client *o = r->p[1 - c->slot];
        LOGI("místnost %d: hráč %s je nedostupný (čekám %d s)", r->id, c->nick, cfg.grace_timeout);
        if (o)
            sendf(o, "OPP_DISCONNECTED");
    } else {
        remove_client(c, 0);
    }
}

/* Převezme stav hráče z grace záznamu 'o' do nově připojeného klienta 'c'. */
static void adopt(Client *c, Client *o)
{
    Room *r = &rooms[o->room];
    snprintf(c->nick, sizeof c->nick, "%s", o->nick);
    c->state = C_ROOM;
    c->room = o->room;
    c->slot = o->slot;
    c->invalid = 0;
    r->p[c->slot] = c;
    free_client(o);

    LOGI("místnost %d: hráč %s se vrátil (%s)", r->id, c->nick, c->addr);
    sendf(c, "HELLO_OK %s RESUME", c->nick);
    send_snapshot(c, r);
    Client *opp = r->p[1 - c->slot];
    if (opp)
        sendf(opp, "OPP_RECONNECTED");
    try_start(r);
}

/* ---------- obsluha příkazů ---------- */

/* "x:y:H|V:len" na Ship; 0 = tvar sedí, pravidla flotily řeší až board_place */
static int parse_ship(const char *t, Ship *s)
{
    char tmp[16], *f[4];
    int n = 0;
    if (strlen(t) >= sizeof tmp)
        return -1;
    int colons = 0;
    for (const char *q = t; *q; q++)
        colons += (*q == ':');
    if (colons != 3)                       /* přesně 4 položky x:y:smer:delka */
        return -1;
    snprintf(tmp, sizeof tmp, "%s", t);
    char *p = tmp;
    while (n < 4) {
        f[n++] = p;
        char *c = strchr(p, ':');
        if (!c)
            break;
        *c = '\0';
        p = c + 1;
    }
    if (n != 4 || strchr(f[3], ':'))
        return -1;
    if (proto_parse_int(f[0], 0, BOARD_SIZE - 1, &s->x) || proto_parse_int(f[1], 0, BOARD_SIZE - 1, &s->y))
        return -1;
    if (strcmp(f[2], "H") == 0)
        s->dir = 'H';
    else if (strcmp(f[2], "V") == 0)
        s->dir = 'V';
    else
        return -1;
    if (proto_parse_int(f[3], 1, MAX_SHIP_LEN, &s->len))
        return -1;
    s->hits = 0;
    return 0;
}

/* Každý h_* vrací 1 při úspěšně provedeném příkazu. */

static int h_hello(Client *c, int n, char **tok)
{
    if (n != 3) { bad(c, E_BADARG, "BAD_ARG"); return 0; }
    if (c->state != C_NEW) { bad(c, E_BADSTATE, "BAD_STATE"); return 0; }
    if (!proto_valid_nick(tok[2])) { bad(c, E_NICKINVALID, "NICK_INVALID"); return 0; }

    Client *o = find_by_nick(tok[2], c);
    if (o) {
        if (o->fd >= 0) {
            err(c, E_NICKTAKEN, "NICK_TAKEN");
            return 0;
        }
        adopt(c, o);
        return 1;
    }
    if (count_players() >= cfg.max_players) {
        err(c, E_FULL, "SERVER_FULL");
        c->kill = 1;
        LOGW("server plný, odmítám %s", c->addr);
        return 0;
    }
    snprintf(c->nick, sizeof c->nick, "%s", tok[2]);
    c->state = C_LOBBY;
    LOGI("přihlášen hráč %s (%s)", c->nick, c->addr);
    sendf(c, "HELLO_OK %s LOBBY", c->nick);
    return 1;
}

static int h_list(Client *c, int n)
{
    if (n != 2) { bad(c, E_BADARG, "BAD_ARG"); return 0; }
    if (c->state != C_LOBBY) { bad(c, E_BADSTATE, "BAD_STATE"); return 0; }
    char buf[MAX_LINE];
    int len = snprintf(buf, sizeof buf, "ROOMS %d", cfg.max_rooms);
    for (int i = 0; i < cfg.max_rooms && len < (int)sizeof buf - 16; i++) {
        Room *r = &rooms[i];
        char ph = r->phase == R_PLAYING ? 'G' : (r->phase == R_PLACING ? 'P' : 'W');
        len += snprintf(buf + len, sizeof buf - (size_t)len, " %d:%d:%c", r->id, room_count(r), ph);
    }
    sendf(c, "%s", buf);
    return 1;
}

static int h_join(Client *c, int n, char **tok)
{
    int id;
    if (n != 3) { bad(c, E_BADARG, "BAD_ARG"); return 0; }
    if (c->state != C_LOBBY) { bad(c, E_BADSTATE, "BAD_STATE"); return 0; }
    if (proto_parse_int(tok[2], 1, 1000000, &id) || id > cfg.max_rooms) {
        bad(c, E_NOROOM, "NO_SUCH_ROOM");
        return 0;
    }
    Room *r = &rooms[id - 1];
    if (room_count(r) >= 2) {
        err(c, E_ROOMFULL, "ROOM_FULL");
        return 0;
    }
    int slot = r->p[0] ? 1 : 0;
    r->p[slot] = c;
    c->state = C_ROOM;
    c->room = id - 1;
    c->slot = slot;
    board_reset(&r->b[0]);
    board_reset(&r->b[1]);
    LOGI("místnost %d: vstoupil %s", id, c->nick);
    if (slot == 1) {
        Client *o = r->p[0];
        r->phase = R_PLACING;
        sendf(c, "JOINED %d %s", id, o->nick);
        sendf(o, "OPP_JOINED %s", c->nick);
    } else {
        r->phase = R_WAITING;
        sendf(c, "JOINED %d -", id);
    }
    return 1;
}

static int h_leave(Client *c, int n)
{
    if (n != 2) { bad(c, E_BADARG, "BAD_ARG"); return 0; }
    if (c->state != C_ROOM) { bad(c, E_BADSTATE, "BAD_STATE"); return 0; }
    leave_room(c, 0);
    c->state = C_LOBBY;
    c->room = -1;
    sendf(c, "LEFT");
    return 1;
}

static int h_place(Client *c, int n, char **tok)
{
    if (n != 2 + NUM_SHIPS) { bad(c, E_BADARG, "BAD_ARG"); return 0; }
    if (c->state != C_ROOM) { bad(c, E_BADSTATE, "BAD_STATE"); return 0; }
    Room *r = &rooms[c->room];
    if (r->phase != R_PLACING || r->b[c->slot].placed) { bad(c, E_BADSTATE, "BAD_STATE"); return 0; }

    Ship ships[NUM_SHIPS];
    for (int i = 0; i < NUM_SHIPS; i++) {
        if (parse_ship(tok[2 + i], &ships[i]) != 0) {
            bad(c, E_BADARG, "BAD_ARG");
            return 0;
        }
    }
    if (board_place(&r->b[c->slot], ships, NUM_SHIPS) != 0) {
        bad(c, E_BADPLACE, "BAD_PLACEMENT");
        return 0;
    }
    LOGI("místnost %d: %s rozmístil flotilu", r->id, c->nick);
    sendf(c, "PLACED");
    Client *o = r->p[1 - c->slot];
    if (o)
        sendf(o, "OPP_READY");
    try_start(r);
    return 1;
}

/* po zásahu střílí dál, po minutí se tah přehodí; poslední potopená loď ukončí hru */
static int h_fire(Client *c, int n, char **tok)
{
    int x, y;
    if (n != 4) { bad(c, E_BADARG, "BAD_ARG"); return 0; }
    if (c->state != C_ROOM) { bad(c, E_BADSTATE, "BAD_STATE"); return 0; }
    Room *r = &rooms[c->room];
    if (r->phase != R_PLAYING) { bad(c, E_BADSTATE, "BAD_STATE"); return 0; }
    Client *o = r->p[1 - c->slot];
    if (r->p[r->turn] != c) { bad(c, E_NOTTURN, "NOT_YOUR_TURN"); return 0; }
    if (!o || o->fd < 0) { err(c, E_PAUSED, "PAUSED"); return 0; }
    if (proto_parse_int(tok[2], 0, BOARD_SIZE - 1, &x) || proto_parse_int(tok[3], 0, BOARD_SIZE - 1, &y)) {
        bad(c, E_BADARG, "BAD_ARG");
        return 0;
    }

    Board *def = &r->b[1 - c->slot];
    int sid;
    int res = board_fire(def, x, y, &sid);
    if (res == FIRE_ALREADY) { bad(c, E_ALREADY, "ALREADY_SHOT"); return 0; }

    char desc[48];
    if (res == FIRE_MISS) {
        snprintf(desc, sizeof desc, "MISS");
    } else if (res == FIRE_HIT) {
        snprintf(desc, sizeof desc, "HIT");
    } else {
        Ship *s = &def->ships[sid];
        snprintf(desc, sizeof desc, "SUNK %d %d %c %d", s->x, s->y, s->dir, s->len);
    }
    LOGI("místnost %d: %s střílí na %d,%d -> %s", r->id, c->nick, x, y, desc);
    sendf(c, "RESULT %d %d %s", x, y, desc);
    sendf(o, "SHOT %d %d %s", x, y, desc);

    if (res == FIRE_SUNK && def->alive == 0) {
        gameover(r, c, "FLEET");
        return 1;
    }
    if (res == FIRE_MISS)
        r->turn = 1 - r->turn;
    sendf(r->p[0], "TURN %s", r->p[r->turn]->nick);
    sendf(r->p[1], "TURN %s", r->p[r->turn]->nick);
    return 1;
}

static void process_line(Client *c, char *line)
{
    char *tok[MAX_TOKENS];
    int n;
    int ok = 0;
    if (cfg.verbose)
        LOGI("<- %s: %s", client_name(c), line);

    n = proto_tokenize(line, tok, MAX_TOKENS);
    if (n < 0) {
        bad(c, E_SYNTAX, "SYNTAX");
        return;
    }
    const char *cmd = tok[1];
    if (strcmp(cmd, "PING") == 0) {
        if (n != 2) { bad(c, E_BADARG, "BAD_ARG"); return; }
        sendf(c, "PONG");
        return;                          /* PING nenuluje počítadlo chyb */
    } else if (strcmp(cmd, "HELLO") == 0) {
        ok = h_hello(c, n, tok);
    } else if (strcmp(cmd, "LIST") == 0) {
        ok = h_list(c, n);
    } else if (strcmp(cmd, "JOIN") == 0) {
        ok = h_join(c, n, tok);
    } else if (strcmp(cmd, "LEAVE") == 0) {
        ok = h_leave(c, n);
    } else if (strcmp(cmd, "PLACE") == 0) {
        ok = h_place(c, n, tok);
    } else if (strcmp(cmd, "FIRE") == 0) {
        ok = h_fire(c, n, tok);
    } else if (strcmp(cmd, "BYE") == 0) {
        if (n != 2) { bad(c, E_BADARG, "BAD_ARG"); return; }
        sendf(c, "BYE_OK");
        flush_client(c);
        remove_client(c, 0);
        return;
    } else {
        bad(c, E_UNKNOWN, "UNKNOWN_CMD");
        return;
    }
    if (ok && c->state != C_FREE)
        c->invalid = 0;                  /* validní příkaz = počítadlo od nuly */
}

/* ---------- síť ---------- */

/* řádky skládám po bajtech, takže nevadí, když přijdou rozdělené do víc segmentů */
static void on_readable(Client *c)
{
    char buf[2048];
    ssize_t n = recv(c->fd, buf, sizeof buf, 0);
    if (n == 0) {
        client_lost(c, "protistrana ukončila spojení");
        return;
    }
    if (n < 0) {
        if (errno == EAGAIN || errno == EWOULDBLOCK || errno == EINTR)
            return;
        client_lost(c, strerror(errno));
        return;
    }
    c->last_rx = now_sec();
    for (ssize_t i = 0; i < n; i++) {
        if (c->state == C_FREE || c->fd < 0 || c->kill)
            break;
        char ch = buf[i];
        if (ch == '\n') {
            c->in[c->inlen] = '\0';
            c->inlen = 0;
            process_line(c, c->in);
        } else if (c->inlen >= MAX_LINE) {
            LOGW("%s: příliš dlouhý řádek, odpojuji", client_name(c));
            sendf(c, "ERR %d SYNTAX", E_SYNTAX);
            c->kill = 1;
        } else {
            c->in[c->inlen++] = ch;
        }
    }
}

static void set_nonblock(int fd)
{
    int fl = fcntl(fd, F_GETFL, 0);
    if (fl >= 0)
        fcntl(fd, F_SETFL, fl | O_NONBLOCK);
}

static void on_accept(void)
{
    for (;;) {
        struct sockaddr_in sa;
        socklen_t sl = sizeof sa;
        int fd = accept(lfd, (struct sockaddr *)&sa, &sl);
        if (fd < 0)
            return;
        set_nonblock(fd);
        int one = 1;
        setsockopt(fd, IPPROTO_TCP, TCP_NODELAY, &one, sizeof one);

        /* volný slot v poli; když žádný není, pošlu SERVER_FULL rovnou a zavřu */
        Client *c = NULL;
        for (int i = 0; i < ncl; i++)
            if (clients[i].state == C_FREE) { c = &clients[i]; break; }
        if (!c) {
            static const char msg[] = "LODE ERR 20 SERVER_FULL\n";
            (void)!send(fd, msg, sizeof msg - 1, MSG_NOSIGNAL);
            close(fd);
            LOGW("příliš mnoho spojení, odmítám");
            continue;
        }
        memset(c, 0, sizeof *c);
        c->state = C_NEW;
        c->fd = fd;
        c->room = -1;
        c->last_rx = c->since = now_sec();
        char ip[INET_ADDRSTRLEN];
        inet_ntop(AF_INET, &sa.sin_addr, ip, sizeof ip);
        snprintf(c->addr, sizeof c->addr, "%s:%d", ip, ntohs(sa.sin_port));
        LOGI("nové spojení z %s", c->addr);
    }
}

/* časovače (HELLO, idle, konec grace), volá se po každém poll() */
static void tick(void)
{
    long now = now_sec();
    for (int i = 0; i < ncl; i++) {
        Client *c = &clients[i];
        if (c->state == C_FREE)
            continue;
        if (c->kill) {
            flush_client(c);
            c->kill = 0;
            if (c->fd >= 0)
                client_lost(c, "odpojen serverem");
            continue;
        }
        if (c->fd >= 0) {
            if (c->state == C_NEW && now - c->since > HELLO_TIMEOUT)
                client_lost(c, "nepřišlo HELLO");
            else if (now - c->last_rx > cfg.idle_timeout)
                client_lost(c, "timeout - žádná data");
        } else if (c->state == C_ROOM && now - c->since > cfg.grace_timeout) {
            LOGI("hráč %s byl nedostupný příliš dlouho", c->nick);
            remove_client(c, 1);
        }
    }
}

static void on_signal(int sig)
{
    (void)sig;
    running = 0;
}

int server_init(const Config *c)
{
    cfg = *c;
    struct sigaction sa;
    memset(&sa, 0, sizeof sa);
    sa.sa_handler = on_signal;
    sigaction(SIGINT, &sa, NULL);
    sigaction(SIGTERM, &sa, NULL);
    signal(SIGPIPE, SIG_IGN);

    ncl = cfg.max_players * 2 + 8;
    clients = calloc((size_t)ncl, sizeof *clients);
    rooms = calloc((size_t)cfg.max_rooms, sizeof *rooms);
    if (!clients || !rooms)
        return -1;
    for (int i = 0; i < ncl; i++) {
        clients[i].fd = -1;
        clients[i].room = -1;
    }
    for (int i = 0; i < cfg.max_rooms; i++) {
        rooms[i].id = i + 1;
        room_reset(&rooms[i]);
    }

    lfd = socket(AF_INET, SOCK_STREAM, 0);
    if (lfd < 0)
        return -1;
    int one = 1;
    setsockopt(lfd, SOL_SOCKET, SO_REUSEADDR, &one, sizeof one);
    struct sockaddr_in a;
    memset(&a, 0, sizeof a);
    a.sin_family = AF_INET;
    a.sin_port = htons((uint16_t)cfg.port);
    if (inet_pton(AF_INET, cfg.addr, &a.sin_addr) != 1) {
        LOGE("neplatná IPv4 adresa '%s'", cfg.addr);
        return -1;
    }
    if (bind(lfd, (struct sockaddr *)&a, sizeof a) < 0 || listen(lfd, 64) < 0) {
        LOGE("bind/listen na %s:%d selhalo: %s", cfg.addr, cfg.port, strerror(errno));
        return -1;
    }
    set_nonblock(lfd);
    LOGI("server naslouchá na %s:%d (místností %d, max. hráčů %d, idle %d s, grace %d s)",
         cfg.addr, cfg.port, cfg.max_rooms, cfg.max_players, cfg.idle_timeout, cfg.grace_timeout);
    return 0;
}

void server_run(void)
{
    struct pollfd *pfd = calloc((size_t)ncl + 1, sizeof *pfd);
    int *map = calloc((size_t)ncl + 1, sizeof *map);
    if (!pfd || !map) {
        LOGE("nedostatek paměti");
        free(pfd);
        free(map);
        return;
    }

    /* pfd se skládá znovu každé kolo, map[k] = index klienta pro pfd[k] */
    while (running) {
        int np = 0;
        pfd[np].fd = lfd;
        pfd[np].events = POLLIN;
        map[np++] = -1;
        for (int i = 0; i < ncl; i++) {
            Client *c = &clients[i];
            if (c->state == C_FREE || c->fd < 0)
                continue;
            pfd[np].fd = c->fd;
            pfd[np].events = POLLIN | (c->outlen > 0 ? POLLOUT : 0);
            map[np++] = i;
        }
        /* timeout 1 s kvůli tick() a vypnutí signálem */
        int rc = poll(pfd, (nfds_t)np, 1000);
        if (rc < 0 && errno != EINTR) {
            LOGE("poll: %s", strerror(errno));
            break;
        }
        if (rc > 0) {
            if (pfd[0].revents & POLLIN)
                on_accept();
            for (int k = 1; k < np; k++) {
                Client *c = &clients[map[k]];
                if (c->state == C_FREE || c->fd != pfd[k].fd)
                    continue;                /* mezitím odebrán */
                if (pfd[k].revents & POLLOUT)
                    flush_client(c);
                if (pfd[k].revents & (POLLIN | POLLERR | POLLHUP))
                    if (c->fd >= 0 && !c->kill)
                        on_readable(c);
            }
        }
        tick();
    }
    free(pfd);
    free(map);
}

void server_stop(void)
{
    running = 0;
}

void server_shutdown(void)
{
    LOGI("server se ukončuje");
    for (int i = 0; i < ncl; i++) {
        if (clients[i].fd >= 0)
            close(clients[i].fd);
        free(clients[i].out);
    }
    free(clients);
    free(rooms);
    clients = NULL;
    rooms = NULL;
    if (lfd >= 0)
        close(lfd);
    lfd = -1;
}
