"""Minimal headless Archipelago client used only by tools/msgfilter.sh. It
connects as Player2CW4, so the server announces a Join that the DrohaCW4 game
client classifies as relevant=0, and then either checks N of its locations or
checks one location whose item goes to a named player.

    py -3.13 tools/ap_player2.py N PORT              # check the first N missing
    py -3.13 tools/ap_player2.py give:NAME PORT      # check one holding NAME's item

give:NAME scouts the missing locations first, so it knows which item each one
holds and who receives it. The check then makes the server broadcast a typed
ItemSend naming NAME as the receiver. Exit 2 if no missing location holds an
item for NAME.
"""
import asyncio, json, sys, uuid
import websockets

# The port is passed in, because the harness picks a FREE one rather than
# squatting on Archipelago's default and killing whatever is already there.
PORT = sys.argv[2] if len(sys.argv) > 2 else "38281"
HOST = "ws://localhost:%s" % PORT
NAME = "Player2CW4"
GAME = "Creeper World 4"
MODE = sys.argv[1] if len(sys.argv) > 1 else "0"
GIVE_TO = MODE[len("give:"):] if MODE.startswith("give:") else None
N_CHECKS = 0 if GIVE_TO else int(MODE)


async def reply(ws, cmd):
    """The first packet of type cmd, skipping anything else the server sends."""
    for _ in range(30):
        for m in json.loads(await ws.recv()):
            if m["cmd"] == cmd:
                return m
            if m["cmd"] == "ConnectionRefused":
                print("REFUSED", m.get("errors"))
                sys.exit(1)
    print("no %s from the server" % cmd)
    sys.exit(1)


async def main():
    async with websockets.connect(HOST, max_size=None) as ws:
        await ws.recv()  # RoomInfo
        await ws.send(json.dumps([{
            "cmd": "Connect", "game": GAME, "name": NAME, "uuid": str(uuid.uuid4()),
            "version": {"major": 0, "minor": 5, "build": 0, "class": "Version"},
            "items_handling": 7, "tags": [], "slot_data": False, "password": None,
        }]))
        connected = await reply(ws, "Connected")
        missing = connected.get("missing_locations", [])
        print("connected; missing:", len(missing))
        if GIVE_TO:
            slots = {p["name"]: p["slot"] for p in connected.get("players", [])}
            if GIVE_TO not in slots:
                print("no player named %s in this room" % GIVE_TO)
                sys.exit(2)
            await ws.send(json.dumps([{"cmd": "LocationScouts", "locations": missing,
                                       "create_as_hint": 0}]))
            info = await reply(ws, "LocationInfo")
            mine = [i for i in info["locations"] if i["player"] == slots[GIVE_TO]]
            if not mine:
                print("no missing location holds an item for %s" % GIVE_TO)
                sys.exit(2)
            pick = mine[0]
            await ws.send(json.dumps([{"cmd": "LocationChecks",
                                       "locations": [pick["location"]]}]))
            print("gave: location %d holds item %d for %s"
                  % (pick["location"], pick["item"], GIVE_TO))
        elif N_CHECKS and missing:
            locs = missing[:N_CHECKS]
            await ws.send(json.dumps([{"cmd": "LocationChecks", "locations": locs}]))
            print("checked:", locs)
        await asyncio.sleep(3)
    print("player2 done")

asyncio.run(main())
