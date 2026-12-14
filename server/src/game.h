/* game.h - pravidla hry Lodě (10x10, flotila 4x1, 3x2, 2x3, 1x4, lodě se nesmí dotýkat) */
#ifndef GAME_H
#define GAME_H

#define BOARD_SIZE 10
#define CELLS      (BOARD_SIZE * BOARD_SIZE)
#define NUM_SHIPS  10
#define MAX_SHIP_LEN 4

/* Stav výstřelu na políčko */
enum { SHOT_NONE = 0, SHOT_MISS = 1, SHOT_HIT = 2, SHOT_SUNK = 3 };

/* Výsledek board_fire */
enum { FIRE_ALREADY = -1, FIRE_MISS = 0, FIRE_HIT = 1, FIRE_SUNK = 2 };

typedef struct {
    int  x, y;      /* levý horní konec lodi */
    char dir;       /* 'H' = doprava, 'V' = dolů */
    int  len;       /* 1..4 */
    int  hits;      /* počet zásahů */
} Ship;

typedef struct {
    signed char   cell[CELLS];   /* index lodi na políčku, nebo -1 */
    unsigned char shot[CELLS];   /* SHOT_* */
    Ship          ships[NUM_SHIPS];
    int           nships;
    int           alive;         /* počet nepotopených lodí */
    int           placed;        /* 1 = flotila rozmístěna */
} Board;

void board_reset(Board *b);

/* Ověří a uloží rozmístění flotily. Vrací 0 = OK, jinak <0 (neplatné rozmístění).
 * Kontroluje: počet a délky lodí, hranice, překryv i dotyk (včetně rohů). */
int board_place(Board *b, const Ship *in, int n);

/* Střelba na (x,y); x,y musí být v rozsahu. *ship_idx = index zasažené lodi (nebo -1). */
int board_fire(Board *b, int x, int y, int *ship_idx);

#endif
