# Makefile serveru Lodě (KIV/UPS)
CC      ?= gcc
CFLAGS  ?= -std=gnu11 -Wall -Wextra -O2 -g
SRC     := $(wildcard src/*.c)
OBJ     := $(SRC:src/%.c=build/%.o)
BIN     := lode-server

all: $(BIN)

$(BIN): $(OBJ)
	$(CC) $(CFLAGS) -o $@ $(OBJ)

build/%.o: src/%.c $(wildcard src/*.h) | build
	$(CC) $(CFLAGS) -c $< -o $@

build:
	mkdir -p build

clean:
	rm -rf build $(BIN)

.PHONY: all clean
