#!/usr/bin/env python3
"""Integracni testy serveru Lode (KIV/UPS). Spusteni: python3 tests/test_server.py [cesta k lode-server]"""
import os, socket, subprocess, sys, time, tempfile, traceback

SERVER = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "server", "lode-server")
WRAP = os.environ.get("SERVER_WRAP", "").split()      # napr. SERVER_WRAP="valgrind --leak-check=full"

FLEET = ["0:0:H:4", "0:2:H:3", "5:2:H:3", "0:4:H:2", "4:4:H:2", "8:4:V:2",
         "0:6:H:1", "2:6:H:1", "4:6:H:1", "6:6:H:1"]

def ship_cells(t):
    x, y, d, l = t.split(":"); x, y, l = int(x), int(y), int(l)
    return [(x + (k if d == "H" else 0), y + (k if d == "V" else 0)) for k in range(l)]

class Closed(Exception): pass

class Cli:
    def __init__(self, port, nick=None):
        self.s = socket.create_connection(("127.0.0.1", port)); self.s.settimeout(0.3); self.buf = b""
        if nick: self.hello(nick)
    def send(self, line): self.s.sendall((line + "\n").encode())
    def raw(self, data): self.s.sendall(data)
    def readline(self, timeout=3.0):
        end = time.time() + timeout
        while b"\n" not in self.buf:
            if time.time() > end: return None
            try:
                d = self.s.recv(4096)
            except socket.timeout: continue
            except (ConnectionResetError, BrokenPipeError): raise Closed()
            if not d: raise Closed()
            self.buf += d
        line, self.buf = self.buf.split(b"\n", 1)
        return line.decode()
    def expect(self, prefix, timeout=3.0):
        l = self.readline(timeout)
        assert l is not None, f"timeout, cekal jsem '{prefix}'"
        assert l.startswith("LODE " + prefix), f"cekal '{prefix}', prislo '{l}'"
        return l.split()
    def wait_for(self, prefix, timeout=8.0):
        """ceka na zpravu, mezitim pinguje (aby klient nebyl idle)"""
        end = time.time() + timeout; last = 0
        while time.time() < end:
            if time.time() - last > 1: self.send("LODE PING"); last = time.time()
            l = self.readline(0.4)
            if l is None or l == "LODE PONG": continue
            assert l.startswith("LODE " + prefix), f"cekal '{prefix}', prislo '{l}'"
            return l.split()
        raise AssertionError(f"timeout, cekal jsem '{prefix}'")
    def closed(self, timeout=6.0):
        end = time.time() + timeout
        while time.time() < end:
            try:
                l = self.readline(0.5)
            except Closed: return True
        return False
    def hello(self, nick):
        self.send(f"LODE HELLO {nick}"); return self.expect("HELLO_OK")
    def close(self):
        try: self.s.close()
        except Exception: pass

class Srv:
    def __init__(self, rooms=3, maxp=6, idle=3, grace=4):
        s = socket.socket(); s.bind(("127.0.0.1", 0)); self.port = s.getsockname()[1]; s.close()
        self.log = tempfile.mktemp(suffix=".log")
        self.p = subprocess.Popen(WRAP + [SERVER, "-a", "127.0.0.1", "-p", str(self.port), "-r", str(rooms),
                                  "-m", str(maxp), "-i", str(idle), "-g", str(grace), "-l", self.log],
                                  stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)
        for _ in range(100):
            try: socket.create_connection(("127.0.0.1", self.port)).close(); break
            except OSError: time.sleep(0.1)
    def alive(self): return self.p.poll() is None
    def stop(self):
        self.p.terminate()
        try: rc = self.p.wait(15)
        except subprocess.TimeoutExpired: self.p.kill(); rc = -9
        return rc

def ready(a, b):
    """a, b uz jsou v mistnosti ve fazi PLACING; rozmisti obe flotily a ocekava START"""
    a.send("LODE PLACE " + " ".join(FLEET)); a.expect("PLACED"); b.expect("OPP_READY")
    b.send("LODE PLACE " + " ".join(FLEET)); b.expect("PLACED"); a.expect("OPP_READY")
    assert a.expect("START")[2] == a_nick(a); b.expect("START")

_nicks = {}
def a_nick(c): return _nicks[id(c)]

def mk(srv, room, na, nb):
    a, b = Cli(srv.port, na), Cli(srv.port, nb)
    _nicks[id(a)], _nicks[id(b)] = na, nb
    a.send(f"LODE JOIN {room}"); a.expect("JOINED")
    b.send(f"LODE JOIN {room}"); b.expect("JOINED"); a.expect("OPP_JOINED")
    return a, b

def play_to_end(a, b, na):
    """a (na tahu) vystreli vsechna policka lodi protivnika; kontroluje odpovedi"""
    cells = [(t, c) for t in FLEET for c in ship_cells(t)]
    for i, (t, (x, y)) in enumerate(cells):
        a.send(f"LODE FIRE {x} {y}")
        r = a.expect("RESULT"); s = b.expect("SHOT")
        assert r[2:4] == [str(x), str(y)] and s[2:4] == [str(x), str(y)]
        last_of_ship = (x, y) == ship_cells(t)[-1]
        assert r[4] == ("SUNK" if last_of_ship else "HIT"), r
        if last_of_ship:
            x0, y0, d, l = t.split(":"); assert r[5:9] == [x0, y0, d, l], r
        if i < len(cells) - 1:
            assert a.expect("TURN")[2] == na; assert b.expect("TURN")[2] == na
    ga, gb = a.expect("GAMEOVER"), b.expect("GAMEOVER")
    assert ga[2:] == [na, "FLEET"] and gb[2:] == [na, "FLEET"]

# ---------------------------------------------------------------- testy
def t_full_games_no_restart():
    srv = Srv()
    for rnd in range(3):                                   # vice her po sobe bez restartu serveru
        a, b = mk(srv, 1, "Anna", "Bob"); ready(a, b); play_to_end(a, b, "Anna")
        a.send("LODE LIST"); l = a.expect("ROOMS"); assert l[2] == "3" and l[3] == "1:0:W", l
        a.close(); b.close(); time.sleep(0.2)
    assert srv.alive(); return srv

def t_turn_rules():
    srv = Srv(); a, b = mk(srv, 1, "Anna", "Bob"); ready(a, b)
    b.send("LODE FIRE 0 0"); assert b.expect("ERR")[2] == "10"        # NOT_YOUR_TURN
    a.send("LODE FIRE 9 9"); assert a.expect("RESULT")[4] == "MISS"; b.expect("SHOT")
    assert a.expect("TURN")[2] == "Bob" and b.expect("TURN")[2] == "Bob"   # minuti se tah prepina
    b.send("LODE FIRE 0 0"); assert b.expect("RESULT")[4] == "HIT"; a.expect("SHOT")
    assert a.expect("TURN")[2] == "Bob"; b.expect("TURN")                   # po zasahu strili znovu
    b.send("LODE FIRE 0 0"); assert b.expect("ERR")[2] == "11"          # ALREADY_SHOT
    b.send("LODE FIRE 10 0"); assert b.expect("ERR")[2] == "3"          # BAD_ARG
    b.send("LODE FIRE -1 0"); assert b.expect("ERR")[2] == "3"
    return srv

def t_garbage():
    srv = Srv()
    c = Cli(srv.port)                                                  # nahodna binarni data
    try:
        with open("/dev/urandom", "rb") as f:
            for _ in range(50): c.raw(f.read(2000))
    except (BrokenPipeError, ConnectionResetError): pass
    assert c.closed(), "server mel odpojit klienta posilajiciho nahodna data"
    c = Cli(srv.port); c.raw(b"A" * 5000); assert c.closed(), "dlouhy radek bez LF"
    c = Cli(srv.port, "ok"); c.send("LODE"); c.expect("ERR"); c.send("LODE  LIST"); c.expect("ERR")
    c.send("LODE LIST"); c.expect("ROOMS"); c.send("hello world"); c.expect("ERR")   # citac se po validni zprave nuluje
    c.send("LODE FOO"); c.expect("ERR"); c.send("LODE HELLO x"); assert c.expect("ERR")[2] == "4"
    c.expect("ERR"); assert c.closed()                                   # TOO_MANY_ERRORS + odpojeni
    c = Cli(srv.port); c.send("LODE HELLO bad nick"); c.expect("ERR"); c.send("LODE HELLO bad-nick"); assert c.expect("ERR")[2] == "6"
    c.send("LODE HELLO " + "x" * 17); c.expect("ERR"); assert c.closed()
    assert srv.alive(); return srv

def t_invalid_states_and_placement():
    srv = Srv(rooms=10, maxp=40); c = Cli(srv.port, "Anna")
    c.send("LODE PLACE " + " ".join(FLEET)); assert c.expect("ERR")[2] == "4"       # PLACE v lobby
    c.send("LODE FIRE 1 1"); assert c.expect("ERR")[2] == "4"                       # FIRE v lobby
    c.send("LODE LIST"); c.expect("ROOMS")                                           # validni zprava nuluje pocitadlo
    c.send("LODE JOIN 0"); assert c.expect("ERR")[2] == "8"
    c.send("LODE JOIN 11"); assert c.expect("ERR")[2] == "8"
    c.send("LODE JOIN abc"); assert c.expect("ERR")[2] == "8"                        # 3. chyba v rade
    assert c.expect("ERR")[2] == "30"; assert c.closed(3)                            # TOO_MANY_ERRORS + odpojeni
    bads = {
        "prekryv":        ["0:0:H:4"] * 10,
        "dotyk rohem":    ["0:0:H:4", "4:1:H:3"] + FLEET[2:],
        "mimo desku":     ["7:0:H:4"] + FLEET[1:],
        "dotyk hranou":   FLEET[:9] + ["0:1:H:1"],
        "malo lodi":      FLEET[:5],
        "spatna flotila": FLEET[:9] + ["6:6:H:2"],
        "spatny format":  FLEET[:9] + ["6:6:X:1"],
        "zaporne x":      FLEET[:9] + ["-1:6:H:1"],
        "delka 5":        FLEET[:9] + ["6:6:H:5"],
    }
    for i, (name, bad) in enumerate(bads.items(), start=1):
        a, b = mk(srv, i, f"A{i}", f"B{i}")
        a.send("LODE PLACE " + " ".join(bad)); r = a.expect("ERR"); assert r[2] in ("3", "9"), (name, r)
        a.send("LODE PLACE " + " ".join(FLEET)); a.expect("PLACED")               # a po chybe dal funguje
    return srv

def t_reconnect():
    srv = Srv(grace=10); a, b = mk(srv, 1, "Anna", "Bob"); ready(a, b)
    a.send("LODE FIRE 0 0"); a.expect("RESULT"); b.expect("SHOT"); a.expect("TURN"); b.expect("TURN")
    a.send("LODE FIRE 9 9"); a.expect("RESULT"); b.expect("SHOT"); a.expect("TURN"); b.expect("TURN")   # na tahu Bob
    a.close()
    b.expect("OPP_DISCONNECTED")
    b.send("LODE FIRE 3 3"); assert b.expect("ERR")[2] == "12"                 # PAUSED
    a = Cli(srv.port); a.send("LODE HELLO Bob"); assert a.expect("ERR")[2] == "5"   # NICK_TAKEN (Bob je pripojen)
    a.close(); a = Cli(srv.port)
    a.send("LODE HELLO Anna"); r = a.expect("HELLO_OK"); assert r[3] == "RESUME", r
    snap = a.expect("SNAP"); assert snap[2:] == ["1", "PLAYING", "Bob", "1", "1", "Bob"], snap
    own = a.expect("SYNC_OWN")[2]; en = a.expect("SYNC_ENEMY")[2]; a.expect("SYNC_END")
    assert own[0] == "S" and en[0] == "X" and en[99] == "o", (own, en)
    return srv

def t_reconnect_state():
    srv = Srv(grace=10); a, b = mk(srv, 1, "Anna", "Bob"); ready(a, b)
    a.send("LODE FIRE 0 0"); a.expect("RESULT"); b.expect("SHOT"); a.expect("TURN"); b.expect("TURN")      # zasah (Anna strili znovu)
    a.send("LODE FIRE 9 9"); a.expect("RESULT"); b.expect("SHOT"); a.expect("TURN"); b.expect("TURN")      # minuti
    b.send("LODE FIRE 9 9"); b.expect("RESULT"); a.expect("SHOT"); b.expect("TURN"); a.expect("TURN")      # Bob minul, na tahu Anna
    a.close(); b.expect("OPP_DISCONNECTED")
    a = Cli(srv.port); r = None
    a.send("LODE HELLO Anna"); assert a.expect("HELLO_OK")[3] == "RESUME"
    snap = a.expect("SNAP"); assert snap[2:] == ["1", "PLAYING", "Bob", "1", "1", "Anna"], snap
    own = a.expect("SYNC_OWN")[2]; en = a.expect("SYNC_ENEMY")[2]; a.expect("SYNC_END")
    assert own[99] == "o" and own[0] == "S" and en[0] == "X" and en[99] == "o", (own, en)
    b.expect("OPP_RECONNECTED")
    a.send("LODE FIRE 1 0"); assert a.expect("RESULT")[4] == "HIT"; b.expect("SHOT")           # hra pokracuje
    return srv

def t_long_outage():
    srv = Srv(grace=3); a, b = mk(srv, 1, "Anna", "Bob"); ready(a, b)
    a.close(); b.expect("OPP_DISCONNECTED")
    g = b.wait_for("GAMEOVER", 8); assert g[2:] == ["Bob", "TIMEOUT"], g
    b.send("LODE LIST"); b.expect("ROOMS")                                        # Bob zpet v lobby
    a = Cli(srv.port); a.send("LODE HELLO Anna"); assert a.expect("HELLO_OK")[3] == "LOBBY"   # Anna se vraci jako novy hrac
    a.send("LODE JOIN 1"); a.expect("JOINED"); return srv

def t_idle_timeout():
    srv = Srv(idle=2, grace=10); a, b = mk(srv, 1, "Anna", "Bob"); ready(a, b)
    b.wait_for("OPP_DISCONNECTED", 6)                                             # Anna mlci > idle -> vypadek
    assert a.closed(3)
    c = Cli(srv.port)                                                              # bez HELLO
    assert c.closed(14), "klient bez HELLO ma byt odpojen"
    return srv

def t_bye_and_leave():
    srv = Srv(); a, b = mk(srv, 1, "Anna", "Bob"); ready(a, b)
    a.send("LODE BYE"); a.expect("BYE_OK")
    g = b.expect("GAMEOVER"); assert g[2:] == ["Bob", "FORFEIT"]
    a, b2 = mk(srv, 2, "Cyril", "Dana")                                            # LEAVE pred startem
    b2.send("LODE LEAVE"); b2.expect("LEFT"); a.expect("OPP_LEFT")
    b2.send("LODE LIST"); l = b2.expect("ROOMS"); assert l[3:5] == ["1:0:W", "2:1:W"], l
    return srv

def t_parallel_rooms():
    srv = Srv(); a, b = mk(srv, 1, "A1", "B1"); c, d = mk(srv, 2, "A2", "B2"); ready(a, b); ready(c, d)
    cells = [(t, cc) for t in FLEET for cc in ship_cells(t)]
    # strida: strely v obou mistnostech se prokladaji
    for i, (t, (x, y)) in enumerate(cells):
        a.send(f"LODE FIRE {x} {y}"); c.send(f"LODE FIRE {x} {y}")
        assert a.expect("RESULT")[4] in ("HIT", "SUNK"); b.expect("SHOT")
        assert c.expect("RESULT")[4] in ("HIT", "SUNK"); d.expect("SHOT")
        if i < len(cells) - 1:
            for z in (a, b, c, d): z.expect("TURN")
    for z in (a, b, c, d): assert z.expect("GAMEOVER")[3] == "FLEET"
    return srv

def t_limits():
    srv = Srv(rooms=3, maxp=3); cs = [Cli(srv.port, f"P{i}") for i in range(3)]
    c = Cli(srv.port); c.send("LODE HELLO P9"); assert c.expect("ERR")[2] == "20"; assert c.closed(3)   # SERVER_FULL
    cs[0].send("LODE JOIN 1"); cs[0].expect("JOINED"); cs[1].send("LODE JOIN 1"); cs[1].expect("JOINED"); cs[0].expect("OPP_JOINED")
    cs[2].send("LODE JOIN 1"); assert cs[2].expect("ERR")[2] == "7"                 # ROOM_FULL
    cs[2].send("LODE JOIN 2"); cs[2].expect("JOINED")
    return srv

TESTS = [t_full_games_no_restart, t_turn_rules, t_garbage, t_invalid_states_and_placement, t_reconnect,
         t_reconnect_state, t_long_outage, t_idle_timeout, t_bye_and_leave, t_parallel_rooms, t_limits]

if __name__ == "__main__":
    failed = 0; names = sys.argv[2:] if len(sys.argv) > 2 else None
    for t in TESTS:
        if names and t.__name__ not in names: continue
        srv = None
        try:
            srv = t(); assert srv.alive(), "server spadl"; print("OK    ", t.__name__)
        except BaseException as e:
            failed += 1; print("FAIL  ", t.__name__, "->", repr(e)); traceback.print_exc(limit=3)
        finally:
            if srv:
                rc = srv.stop()
                if rc not in (0, -15): print("   server skoncil s kodem", rc)
    print("VYSLEDEK:", "vse OK" if not failed else f"{failed} selhalo"); sys.exit(1 if failed else 0)
