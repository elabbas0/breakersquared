# Two players (Steam or direct)

A first demo: two players, each a camera on legs, in the hauler test scene with both trucks (FORILLA and GROG).
Each starts on a different random spawn point. Either can drive or ride in either truck. Peer-to-peer: one player
hosts, there is no server. **None of this has been run yet**: it compiles against Unity 6000.3.29f1 and the
Steamworks.NET source, and that is all that has been checked.

## Play

1. **Breaker ▸ Hauler ▸ Build Test Scene**, then Play (or build the exe: File ▸ Build Profiles).
2. The menu is top-left; **F1** shows and hides it.

| To | Do |
|---|---|
| Host over Steam | **Host with Steam**, then **Invite a friend** (opens the Steam overlay) |
| Join over Steam | accept the invite in Steam; the game joins by itself |
| Test on one PC | start the game twice; in one **Host directly**, in the other **Join directly** with `127.0.0.1` |
| Play on a LAN | host as above; the guest types the host's address. Port 27777 UDP |
| Get into a truck | **F** at the left door to drive, at the right door to ride |
| Get out | **F**, once the truck has stopped |

Steam needs the Steam client running on both machines. In the editor `steam_appid.txt` in the project root is
used; **copy it next to the built exe**. It holds 480, Valve's public test app; replace it with your own app id
when you have one. Steam cannot run two accounts on one PC, which is what the direct mode is for.

## How it works

* `Scripts/Vehicle/Runtime/Net/` — `NetSession` (link, spawns, seats, menu), `NetVehicle` (one per truck),
  `UdpTransport`, `SteamTransport`, `NetWire` (message format).
* **Steam**: a friends-only lobby of two to find each other, then Steam networking messages (peer-to-peer, relayed
  by Steam when a direct route fails). Only the other lobby member's session is accepted.
* **Trucks**: both players simulate both trucks, so suspension, tyres, sound and smoke work on both screens. The
  player in the driver's seat owns the truck (the host owns an empty one) and sends its pedals and state 20 times a
  second: position, velocity, engine speed, gear, range, locks, parking brake, lights, tyre mode. The other copy is
  driven by those pedals and pulled onto the owner's position; more than 4 m or 35° off, it is snapped there.
* **Seats**: the host decides. A seat can be taken when empty; one player holds one seat. The guest asks, the host
  answers with the whole seat table.
* **Players**: position and heading 20 times a second; the other player is drawn as a capsule with a visor, and sits
  at the seat when in a truck.
* **Leaving**: seats of the player who left are emptied; a guest left alone carries on as single player.

## Known limits

* Two players only, by design of this demo.
* A passenger sees the driver's truck through correction, so on rough ground expect small jumps; the pull strength
  and snap distance are on `NetVehicle`.
* Mud on tyres and body, coolant temperature and fuel are simulated separately on each machine and can differ.
* No rejoin after a drop: host again.
* Direct mode is unencrypted and trusts whoever connects; it is for testing.
* The GROG uses the hauler's engine, gearbox, tyres and sounds for now, and its config has not been tuned.
