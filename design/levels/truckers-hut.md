# The truckers' hut

Built by `HutBuilder.BuildHut` as part of the demo map (depot yard, right of the gate as you drive in, door to
the yard). Written along the *team-level* pipeline of claude-code-game-studios: purpose → look → layout → systems →
art list → checks. Checked by pictures taken in the editor (`perl tools/checkbuild/unity.pl shot …`).

## 1. Purpose (narrative and level design)

The first minute of every day happens here. It has to do four things without a word of instruction:

1. Say **who you work for**: a small haulage firm, thirty years in this yard. Nothing new, nothing wasted.
2. Be **the warm place**. Outside is minus four and blue. Inside is lamp, stove and tea. The player should want
   to stay a moment, and feel the cold when they open the door.
3. Teach **the keys**: the board is the last thing between the table and the door, at eye height, lit.
4. Give a **reason to come back**: tea, stew, the flask and the sandwiches are here and nowhere else.

Beats: stand at the table → look round → the phone rings → take a ring off the board → out of the door, and the
vehicle that flashed is straight ahead in the yard.

## 2. Look (art direction)

- **Period and place:** a northern works hut, put up in the seventies, kept going since. Tarred weatherboard
  outside, pale pine lining inside gone honey-coloured, tin roof, cast-iron stove.
- **Colour:** outside dark and cold (tar-brown boards, grey tin, off-white window frames, the one painted thing
  is the firm's green sign). Inside warm and pale (pine, enamel, lamp light). The window is the picture of the
  cold from the warm.
- **Three things the eye goes to:** the stove (glow in its door), the lamp over the table, the key board by the
  door. Everything else is quieter than those.
- **Lived in, not dressed:** every object has a job (kettle, mugs, coats, boots, wood box, radio, first-aid tin,
  calendar, the map of the district, two photographs of trucks). No clutter that is only clutter.
- **Scale:** 6.2 m × 4.6 m inside the walls, 2.4 m to the wall plate, open rafters to the ridge. Room for four
  people standing and a table for four, no more.

## 3. Layout

Hut frame: floor centre at the origin, **door in the front wall (−Z)**, the long side is X.

```
                back wall (+Z)                      N of the plan = +Z
   +--------------------------------------------+
   | stove      shelves: flask, bread,   first  |
   | + wood     radio, tins, lantern     aid    |
   | box                                        |
   |                 [bench]                    |
 W | calendar     [   table    ]  lamp over     | E   side window (+X)
   | photos       [   4 mugs   ]                |
   | map             [bench]                    |
   | coats, boots                               |
   +----[ door ]--[keys]----[  window  ]--------+
        step        ^            ^ looks onto the yard
                  key board
   front wall (−Z), sign over the door, bench and barrel outside
```

- **Critical path:** table → key board → door. Two and a half metres, nothing in the way.
- **Sight lines:** from the table, the front window frames the yard and the vehicles. From the door, the key
  board is at the right hand. From outside, the sign and the lit window say "this one".
- **Where people stand:** four places round the table, each clear of the benches and of each other.
- **Outside:** a step, a bench under the window, a water barrel at the corner, firewood stacked against the east
  end. They are part of the yard's silhouette, not of the route.

## 4. Systems

| Thing | Where | What it is in the game |
|---|---|---|
| Key board, three rings | front wall, inside, between door and window | `KeyBoard`: take a ring, that vehicle is yours |
| Teapot | table | `HutComforts` "Tea": thirst and warmth |
| Stew pot | on the stove | "Stew": hunger and warmth |
| Flask, sandwiches | back-wall shelf | "Flask", "Sandwiches": carried food and drink |
| Stove | back-left corner | "Stove": warm within 4.5 m (`PlayerNeeds`) |
| Spawn points | four places at the table | `NetSession.SpawnPoints` |
| Lamp | over the table | a real light, warm, no shadows |

Solid: floor, four walls (the doorway open), roof, table, benches, stove, wood box, the outside bench, barrel
and woodpile. Not solid: everything small.

## 5. Art list

Structure: plinth, floor boards, weatherboard walls with pine lining, framed door opening with a ledged plank
door standing open, two windows with frames, glazing bars, glass and sills, gable ends, tie beams and rafters,
tin roof with fascia and ridge cap, flue through the roof with a cowl.

Inside: stove (hearth slab, legs, body, door with glow, top plate, flue), kettle, stew pot, wood box with logs,
table, two benches, four mugs, teapot, newspaper, rag rug, hanging lamp, shelves with brackets, flask, sandwich
parcel, radio, tins, storm lantern, first-aid tin, calendar, two framed photographs, the district map, coat rail
with coats and a hard hat, boot tray with boots, curtains.

Outside: step, the firm's sign, bench, water barrel, firewood stack, shovel, aerial.

## 6. Checks

- [x] Reads as a hut from across the yard: roof shape, the sign standing on the eave, the window.
- [x] Outside is not a black box in shade: boards, frames and sign can be told apart.
- [x] Door opening clear (0.95 × 2.02 m); nothing in the path from table to door.
- [x] No light through the walls or the roof from inside; no flicker where two surfaces meet.
- [ ] The stove, the lamp and the key board are the three brightest things inside. (Seen only by day so far, when the
      windows outshine them: to be looked at after dark.)
- [x] Every usable thing (keys, tea, stew, flask, sandwiches) sits on something and can be seen from the table.
- [ ] Spawn places are on the floor, inside, clear of furniture. (Placed so by the numbers; not yet stood in.)
- [x] From the table the front window shows the yard.

Ticked from pictures taken in the editor on 2026-12-02 (front, corner, from the door, from the back, the stove, the
west wall, the table, the key board).
