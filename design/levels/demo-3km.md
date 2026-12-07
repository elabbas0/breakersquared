# Demo — 3 km × 3 km

Built by **Breaker ▸ Maps ▸ Demo 3 km** (`WorldBuilder.BuildDemoWorld`, seed 44, `WorldPlan.ConfigureDemo`).
Plan picture: [demo-3km.png](demo-3km.png) (north up; white = metalled road, brown = tracks, dark dashes = mud).

Written along the lines of the *team-level* pipeline of claude-code-game-studios: purpose → look → layout →
systems → checks. This file is the record; the generator is the source of truth for coordinates.

## Purpose

One sitting, 30–60 minutes, that shows the whole game: take a truck, find a yard nobody has marked for you,
get a load through mud to it, get paid, do it again with a heavier truck. Nothing on screen says how — the
notice boards do.

## Look

Northern lake country, early morning (07:12), low sun through spruce. Two lakes in the north-west, a river
running south-east out of them, hills rising to bare rock in the east. Spruce on the slopes, birch on the
shores and clearing edges, pine on the dry tops. Everything man-made is timber, corrugated iron and concrete,
and none of it is new.

Landmarks to steer by, in the order they are met:

| Landmark | Where | Seen from |
|---|---|---|
| The lakes | north-west | the road north of the depot |
| Long bridge (130 m) | road, north-east of the depot | the lake shore, the quarry track |
| Short bridge (56 m) | road, south-west | the sawmill turn |
| The rock hill and the mast | east, 93 m above the water | most open ground east of the river |

## Layout

Six yards, 4.8 km of metalled road (west edge → depot → east edge), 10.1 km of track, two bridges, 38 stretches
of mud (about a quarter of the track), fords where tracks meet the river.

**The ford south of the long bridge** (added 2026-12-06, design/quick-specs/demo-ford-2026-12-06.md): a 500 m track from the
metalled road at about (−48, 180) across the river to the east's tracks at about (431, 144), 46 m of it through water no
deeper than 0.17 m, kept 90 m clear of the bridge. With the long bridge out on day 1 it is the only way from the depot's
side to the east: depot to mast is 3.7 km by road and track.

| Yard | x, z (m) | Above water | Off the road by | Fuel | Role |
|---|---|---|---|---|---|
| DEPOT | −239, −206 | 24 m | 74 m | yes | start; three trucks; the three notes that explain the job |
| SAWMILL | −996, −791 | 26 m | 0.5 km of track | no | first run: short, one or two mud stretches |
| QUARRY | 440, 219 | 6 m | 0.35 km | no | low ground by the river: the wettest track |
| VILLAGE | 866, 1119 | 5 m | 0.7 km | yes | far north-east; second pump |
| LOGGING CAMP | 816, −596 | 9 m | 1.0 km | no | long forest track, the 3.6 km back way joins here |
| RADIO MAST | 1192, −507 | 93 m | 1.3 km, climbing | no | lookout: reaching it marks every yard |

**Critical path.** Depot → read the board → sawmill run in the flatbed (signposted from the road, ~1.5 km).
That run teaches loading, the compass, a signpost, mud and unloading.

**Second beat.** A load for a yard that is not on the compass (pays a quarter more). Either follow the
signposts, or take the scout car up to the mast first.

**Optional.** The back tracks between yards (1.6 km, 1.0 km, 3.6 km): shorter than the road, much worse going.
The fords. The heavy eight-wheeler with a bridge section over the mast climb.

## Systems on this map

- **No map.** Compass strip under the clock: winds, a pip for every found yard, the load's yard named under it
  with distance (or `?` if not found). `DeliveryGame.Known/Reveal`, `JobHud`.
- **Scouting.** A yard is found within 120 m (380 m from the scout car), by passing its signpost, or all at once
  from the mast. Kept between sessions.
- **Signposts.** One where each yard's track leaves the road (name + distance up the track), a name board at
  each gate. `WorldDetails.BuildSigns`.
- **Notes.** A notice board at every yard; `E` reads a sheet. They carry all the instruction there is:
  the job, no-map, the trucks (depot); soft ground and the winch (sawmill, logging camp); fords and weight
  (quarry); tyres (village); the lookout (mast); diesel (wherever there is a pump). `WorldNote`, `SheetsFor`.
- **Mud.** Follows the track round its bends, uneven in width and depth, ragged edge, wet ground leading into
  it and damp patches between. Deforms, clings, slows (`MudField`). More of it on low ground. `WorldPlan.LayMud`.
- **Bridges.** Real decks on piers; the river runs underneath. `WorldDetails.BuildBridges`.
- **Fuel.** Pumps at the depot and the village only.

## Checks (to do in Unity; nothing here has been seen running)

- [ ] Builds without errors; scene opens at the depot facing the yard.
- [ ] Both bridges: deck meets the road at both ends with no step a truck feels; rails hold; water passes under.
- [ ] Every signpost reads the right way round and stands clear of the track.
- [ ] Every notice board can be read (`E`) and none stands inside a building.
- [ ] Compass: north is north; pips appear when a yard is found; the load's pip stays on the strip.
- [ ] Mud edges: no straight line visible, mud colour sits with the wet ground round it.
- [ ] Mast climb is drivable in the scout car, hard in the flatbed.
- [ ] Frame rate at the depot and on the long bridge (2 × 2 terrain tiles, ~58 k trees).
