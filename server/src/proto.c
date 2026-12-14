/* proto.c - parsování řádků protokolu */
#include "proto.h"
#include <string.h>

int proto_tokenize(char *line, char *tok[], int max_tok)
{
    int n = 0;
    char *p = line;

    if (*p == '\0')
        return -1;
    for (char *q = line; *q; q++) {
        unsigned char ch = (unsigned char)*q;
        if (ch < 0x20 || ch > 0x7E)
            return -1;                    /* řídicí znaky / binární data */
    }

    while (1) {
        char *sp = strchr(p, ' ');
        if (sp)
            *sp = '\0';
        if (*p == '\0')
            return -1;                    /* prázdný token (dvojitá/okrajová mezera) */
        if (n >= max_tok)
            return -1;
        tok[n++] = p;
        if (!sp)
            break;
        p = sp + 1;
    }
    if (n < 2 || strcmp(tok[0], PROTO_MAGIC) != 0)
        return -1;
    return n;
}

int proto_valid_nick(const char *s)
{
    size_t len = strlen(s);
    if (len < 1 || len > MAX_NICK)
        return 0;
    for (size_t i = 0; i < len; i++) {
        char c = s[i];
        int ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                 (c >= '0' && c <= '9') || c == '_';
        if (!ok)
            return 0;
    }
    return 1;
}

int proto_parse_int(const char *s, int lo, int hi, int *out)
{
    size_t len = strlen(s);
    long v = 0;
    if (len < 1 || len > 9)
        return -1;
    for (size_t i = 0; i < len; i++) {
        if (s[i] < '0' || s[i] > '9')
            return -1;
        v = v * 10 + (s[i] - '0');
    }
    if (v < lo || v > hi)
        return -1;
    *out = (int)v;
    return 0;
}
