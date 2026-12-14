/* game.c - logika hrací desky */
#include "game.h"
#include <string.h>

void board_reset(Board *b)
{
    memset(b, 0, sizeof *b);
    memset(b->cell, -1, sizeof b->cell);
}

int board_place(Board *b, const Ship *in, int n)
{
    /* požadovaný počet lodí podle délky: index = délka */
    static const int need[MAX_SHIP_LEN + 1] = { 0, 4, 3, 2, 1 };
    int have[MAX_SHIP_LEN + 1] = { 0 };
    Board tmp;

    if (n != NUM_SHIPS)
        return -1;
    board_reset(&tmp);

    for (int i = 0; i < n; i++) {
        const Ship *s = &in[i];
        if (s->len < 1 || s->len > MAX_SHIP_LEN)
            return -2;
        if (s->dir != 'H' && s->dir != 'V')
            return -3;
        have[s->len]++;
        for (int k = 0; k < s->len; k++) {
            int x = s->x + (s->dir == 'H' ? k : 0);
            int y = s->y + (s->dir == 'V' ? k : 0);
            if (x < 0 || x >= BOARD_SIZE || y < 0 || y >= BOARD_SIZE)
                return -4;                       /* mimo desku */
            if (tmp.cell[y * BOARD_SIZE + x] != -1)
                return -5;                       /* překryv */
            tmp.cell[y * BOARD_SIZE + x] = (signed char)i;
        }
        tmp.ships[i] = *s;
        tmp.ships[i].hits = 0;
    }
    for (int l = 1; l <= MAX_SHIP_LEN; l++)
        if (have[l] != need[l])
            return -6;                           /* špatné složení flotily */

    /* dotyk různých lodí (i diagonálně) je zakázán */
    for (int y = 0; y < BOARD_SIZE; y++) {
        for (int x = 0; x < BOARD_SIZE; x++) {
            int id = tmp.cell[y * BOARD_SIZE + x];
            if (id < 0)
                continue;
            for (int dy = -1; dy <= 1; dy++) {
                for (int dx = -1; dx <= 1; dx++) {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || nx >= BOARD_SIZE || ny < 0 || ny >= BOARD_SIZE)
                        continue;
                    int o = tmp.cell[ny * BOARD_SIZE + nx];
                    if (o >= 0 && o != id)
                        return -7;
                }
            }
        }
    }

    tmp.nships = n;
    tmp.alive = n;
    tmp.placed = 1;
    *b = tmp;
    return 0;
}

int board_fire(Board *b, int x, int y, int *ship_idx)
{
    int idx = y * BOARD_SIZE + x;
    *ship_idx = -1;
    if (b->shot[idx] != SHOT_NONE)
        return FIRE_ALREADY;

    int id = b->cell[idx];
    if (id < 0) {
        b->shot[idx] = SHOT_MISS;
        return FIRE_MISS;
    }

    Ship *s = &b->ships[id];
    *ship_idx = id;
    s->hits++;
    b->shot[idx] = SHOT_HIT;
    if (s->hits < s->len)
        return FIRE_HIT;

    /* potopena: označ všechna její políčka */
    for (int k = 0; k < s->len; k++) {
        int cx = s->x + (s->dir == 'H' ? k : 0);
        int cy = s->y + (s->dir == 'V' ? k : 0);
        b->shot[cy * BOARD_SIZE + cx] = SHOT_SUNK;
    }
    b->alive--;
    return FIRE_SUNK;
}
