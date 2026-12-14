/* log.c - jednoduchý logger */
#include "log.h"
#include <stdio.h>
#include <stdarg.h>
#include <time.h>

static FILE *g_file = NULL;

int log_init(const char *path)
{
    if (path == NULL)
        return 0;
    g_file = fopen(path, "a");
    return g_file ? 0 : -1;
}

void log_close(void)
{
    if (g_file) {
        fclose(g_file);
        g_file = NULL;
    }
}

void log_msg(const char *level, const char *fmt, ...)
{
    char ts[32];
    time_t t = time(NULL);
    struct tm tmv;
    localtime_r(&t, &tmv);
    strftime(ts, sizeof ts, "%Y-%m-%d %H:%M:%S", &tmv);

    char msg[512];
    va_list ap;
    va_start(ap, fmt);
    vsnprintf(msg, sizeof msg, fmt, ap);
    va_end(ap);

    printf("%s [%s] %s\n", ts, level, msg);
    fflush(stdout);
    if (g_file) {
        fprintf(g_file, "%s [%s] %s\n", ts, level, msg);
        fflush(g_file);
    }
}
