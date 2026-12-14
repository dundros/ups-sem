/* main.c - zpracování parametrů příkazové řádky a spuštění serveru Lodě */
#include "server.h"
#include "log.h"

#include <getopt.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static void usage(const char *prog)
{
    fprintf(stderr,
        "Použití: %s [volby]\n"
        "  -a ADRESA   IPv4 adresa pro naslouchání (výchozí 0.0.0.0)\n"
        "  -p PORT     port (výchozí 10000)\n"
        "  -r POCET    počet herních místností 1..100 (výchozí 10)\n"
        "  -m POCET    max. počet hráčů celkem v lobby i ve hře (výchozí 50)\n"
        "  -i SEKUND   timeout nečinného spojení (výchozí 15)\n"
        "  -g SEKUND   doba čekání na návrat nedostupného hráče (výchozí 60)\n"
        "  -l SOUBOR   logovat i do souboru\n"
        "  -v          podrobný log veškeré komunikace\n"
        "  -h          nápověda\n", prog);
}

static int parse_num(const char *s, int lo, int hi, int *out)
{
    char *end;
    long v = strtol(s, &end, 10);
    if (*s == '\0' || *end != '\0' || v < lo || v > hi)
        return -1;
    *out = (int)v;
    return 0;
}

int main(int argc, char **argv)
{
    Config cfg = { "0.0.0.0", 10000, 10, 50, 15, 60, 0 };
    const char *logfile = NULL;
    int opt;

    while ((opt = getopt(argc, argv, "a:p:r:m:i:g:l:vh")) != -1) {
        int bad = 0;
        switch (opt) {
        case 'a': cfg.addr = optarg; break;
        case 'p': bad = parse_num(optarg, 1, 65535, &cfg.port); break;
        case 'r': bad = parse_num(optarg, 1, 100, &cfg.max_rooms); break;
        case 'm': bad = parse_num(optarg, 1, 10000, &cfg.max_players); break;
        case 'i': bad = parse_num(optarg, 1, 3600, &cfg.idle_timeout); break;
        case 'g': bad = parse_num(optarg, 1, 86400, &cfg.grace_timeout); break;
        case 'l': logfile = optarg; break;
        case 'v': cfg.verbose = 1; break;
        default:  usage(argv[0]); return opt == 'h' ? 0 : 2;
        }
        if (bad) {
            fprintf(stderr, "Neplatná hodnota parametru -%c: %s\n", opt, optarg);
            return 2;
        }
    }

    if (log_init(logfile) != 0) {
        fprintf(stderr, "Nelze otevřít logovací soubor %s\n", logfile);
        return 1;
    }
    if (server_init(&cfg) != 0) {
        LOGE("inicializace serveru selhala");
        log_close();
        return 1;
    }
    server_run();
    server_shutdown();
    log_close();
    return 0;
}
