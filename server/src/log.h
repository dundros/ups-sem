/* log.h - jednoduchý logger (stdout + volitelně soubor) */
#ifndef LOG_H
#define LOG_H

/* Otevře logovací soubor (path může být NULL = jen stdout). Vrací 0 / -1. */
int  log_init(const char *path);
void log_close(void);
/* Zapíše řádek s časovým razítkem a úrovní. */
void log_msg(const char *level, const char *fmt, ...) __attribute__((format(printf, 2, 3)));

#define LOGI(...) log_msg("INFO ", __VA_ARGS__)
#define LOGW(...) log_msg("WARN ", __VA_ARGS__)
#define LOGE(...) log_msg("ERROR", __VA_ARGS__)

#endif
