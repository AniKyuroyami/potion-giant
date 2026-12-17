"""Offline check without Roblox Studio: compiles every Lua file and runs the pure logic (map, planner, waves) in a Lua engine.
Uses any lua51.dll on this PC (OBS Studio ships one). Run: python Roblox/check.py"""
import ctypes, glob, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
DLL = next((p for p in (r'C:\Program Files\obs-studio\bin\64bit\lua51.dll',) if os.path.exists(p)), None)
if not DLL:
    sys.exit('no lua51.dll found')
L = ctypes.CDLL(DLL)
L.luaL_newstate.restype = ctypes.c_void_p
L.lua_tolstring.restype = ctypes.c_char_p
for f in ('luaL_openlibs', 'luaL_loadbuffer', 'lua_pcall', 'lua_tolstring', 'lua_settop'):
    getattr(L, f).argtypes = {'luaL_openlibs': [ctypes.c_void_p], 'luaL_loadbuffer': [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t, ctypes.c_char_p],
                              'lua_pcall': [ctypes.c_void_p, ctypes.c_int, ctypes.c_int, ctypes.c_int], 'lua_tolstring': [ctypes.c_void_p, ctypes.c_int, ctypes.c_void_p],
                              'lua_settop': [ctypes.c_void_p, ctypes.c_int]}[f]
s = L.luaL_newstate()
L.luaL_openlibs(s)


def run(src, name, execute):
    b = src.encode()
    err = L.luaL_loadbuffer(s, b, len(b), ('@' + name).encode()) or (execute and L.lua_pcall(s, 0, 0, 0))
    msg = (L.lua_tolstring(s, -1, None) or b'?').decode() if err else None
    L.lua_settop(s, 0)
    return msg


bad = 0
for p in sorted(glob.glob(os.path.join(HERE, 'src', '*', '*.lua'))):
    m = run(open(p, encoding='utf-8').read(), os.path.relpath(p, HERE), False)
    if m:
        bad += 1
        print('SYNTAX', m)
print('%d files compile' % (len(glob.glob(os.path.join(HERE, 'src', '*', '*.lua'))) - bad) if not bad else '%d files do NOT compile' % bad)
if bad:
    sys.exit(1)
shared = os.path.join(HERE, 'src', 'shared').replace('\\', '/')
m = run(open(os.path.join(HERE, 'test_logic.lua'), encoding='utf-8').read().replace('@SHARED@', shared), 'test_logic.lua', True)
print('LOGIC ' + ('FAILED: ' + m if m else 'OK'))
sys.exit(1 if m else 0)
