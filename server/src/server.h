/* server.h - síťová vrstva + herní/lobby logika serveru */
#ifndef SERVER_H
#define SERVER_H

typedef struct {
    const char *addr;      /* IPv4 adresa, na které se naslouchá */
    int         port;
    int         max_rooms;
    int         max_players;   /* celkem v lobby i ve hře */
    int         idle_timeout;  /* s bez dat od klienta = výpadek spojení */
    int         grace_timeout; /* s po které je nedostupný hráč odebrán ze hry */
    int         verbose;       /* 1 = logovat veškerý provoz */
} Config;

/* Vytvoří naslouchající socket, vrací 0 / -1. */
int  server_init(const Config *cfg);
/* Hlavní smyčka (poll); končí po server_stop(). */
void server_run(void);
void server_stop(void);
void server_shutdown(void);

#endif
