/* proto.h - zpracování řádků textového protokolu (bez I/O, bez stavu) */
#ifndef PROTO_H
#define PROTO_H

#define PROTO_MAGIC   "LODE"
#define MAX_LINE      1024   /* max. délka řádku bez '\n' */
#define MAX_TOKENS    16
#define MAX_NICK      16

/* Rozdělí řádek (modifikuje ho) na tokeny oddělené právě jednou mezerou.
 * Povolené znaky jsou jen ASCII 0x20..0x7E. První token musí být PROTO_MAGIC.
 * Vrací počet tokenů (>=2), nebo -1 při porušení formátu. */
int proto_tokenize(char *line, char *tok[], int max_tok);

/* Přezdívka: 1..16 znaků [A-Za-z0-9_] */
int proto_valid_nick(const char *s);

/* Striktní parsování celého čísla (jen číslice, max. 9 znaků) v rozsahu lo..hi. 0 = OK. */
int proto_parse_int(const char *s, int lo, int hi, int *out);

#endif
