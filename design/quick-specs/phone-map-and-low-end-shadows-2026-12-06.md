# Quick Design Spec: A map on the phone (the road line goes) · low-end shadow blotches · fog cuts the draw distance

**Type**: Addition (phone) · Tweak (shadows, wayfinding)
**System**: The phone · Story wayfinding · Graphics budget
**GDD Reference**: `design/game-brief.md` (Keep: the phone); `design/quick-specs/story-wayfinding-2026-12-03.md`, `playtest-fixes-2026-12-06.md`
**Date**: 2026-12-06

## Change Summary

The glowing line laid along the road is removed. In its place the phone gets a **MAP** app: a dot-matrix map in the
phone's own green, showing the roads, the yards you know, where you are and which way you face, and the way along the
roads to where you are going. You look at the phone when you need the road.

On the low graphics levels the sun's shadows showed large dark blotches on open ground near the player (play test
screenshot of 2026-12-06): shadow acne from a coarse shadow map with 16-bit depth stretched over 100 m.

## Rules: the map

1. The phone's home screen reads MESSAGES, TODAY, **MAP**, CALL MARTA, TORCH. MAP opens the map; it needs no signal.
2. The map is north-up, centred on the player. The player is an arrow pointing the way they face (the vehicle's way
   when driving).
3. Drawn on it, all from the scene's own data, nothing written in for one map:
   - every road and track of the scene's `RoadNetwork` (metalled roads solid, tracks dotted when the network knows which is which);
   - each yard the player knows of (`DeliveryGame.Known`), as a small square;
   - the place being gone to, as a blinking flag: the load's destination if the vehicle carries one, else the story's place (`StoryDirector.Goal`). Off the edge of the map, a blinking mark on the edge in its direction;
   - the way there along the roads (`RoadNetwork.Route`, which leaves out a broken bridge), thick.
4. A bar at the top names the place and how far it is along the way (or straight, if there is no way along roads).
5. The wheel or up/down (and OK) step through the zoom levels `Phone.MapSpans`: 250 m, 600 m, 1 500 m across, and
   ALL (the whole road network, centred on it). The bottom line shows the zoom, and BACK.
6. While it is open the screen is redrawn `MapRedraw` (4) times a second.

**For seeded maps later:** the map reads only `RoadNetwork` (which a generator can fill at run time with
`RoadNetwork.Load`) and the yards of `DeliveryGame`, so a new map from a new seed shows itself.

### Also

- The road line (`GuidePath`, its material and dash texture) is removed, and `bake-roads` no longer makes them. It
  now also records which roads are metalled (`RoadNetwork.Paved`), for the map.
- Marta's reminder text ends "SEE THE MAP ON YOUR PHONE" (was "FOLLOW THE SIGNS"). After the day's list a text says: "LOST? PHONE > MAP
  SHOWS THE WAY. M".

## Rules: the shadows

- The sun's shadow depth is 32-bit on every level (was 16).
- The first shadow slice covers more of the near ground on the levels with few slices: Performant (2 slices) 12 % of
  the range, Balanced (3) 7 % and 25 %, High (4) 5 %, 15 %, 35 % (`Level.Splits`).
- The sun's normal bias follows the shadow map's coarseness: Performant 1.8, Balanced 1.2, High 0.75 (`Level.SunNormalBias`).

## Rules: the fog (asked later the same day: "introduce fog, to cut draw distance")

- Each graphics level draws the world only so far (`Level.DrawDistance`, the camera's far plane): Performant 900 m,
  Balanced 1 500 m, High 2 400 m (it was 3 000 m or more on every level).
- A fog closes in before that: its thickness (HDRP mean free path) is the draw distance over `RenderBudget.FogClosure`
  (3.8), so by the far plane only 2 % of the world shows through: 240 m, 395 m, 630 m. The world fades out; it does not end.
- The fog is as thick at every height the ground reaches: its base is the top of the scene's terrain, measured when the
  scene loads (so a seeded map gets the same), thinning out over `FogAbove` (150 m) above it. The old fog thinned above
  220 m, which would have left the high hills unfogged and cut off at the far plane.
- The sky gets the same fog out to the draw distance, so the last hills and the horizon are one colour.
- Rain still thickens it (the rain's fog lies over this one). The scene keeps its own fog colour and volumetric settings.
- `DrawDistance` 0 on a level leaves the scene's own far plane and fog alone.

## Play test of the map, the same evening

| You said | Change |
|---|---|
| The phone can't be read unless close | The screen has one pixel or less per dot at arm's length (84 × 112 dots in about 85 × 115 pixels at 1080p), and the picture's sub-pixel jitter (TAA) smears one-dot strokes. Taken out, it is now held nearer the eyes (`PhoneHandset.ReadReach` 0.55 of the old distance, about 1.8× bigger on screen; the same place in view). The screen's picture is drawn 4 × 4 pixels a dot with a faint gap between dots (an LCD's grid) and is mip-mapped, so it stays steady instead of shimmering when small. |
| It doesn't show the path; it should go from us, like a sat-nav, updating as we go | The way is always drawn, from the player's arrow: thick along the roads, dashed where it leaves them. Searched once per goal: every stretch of road the player could be on gets a way to its point nearest the goal (`RoadNetwork.Route`); a way that cannot reach the goal by road ends there, never within `DeadEndClear` (60 m) of a missing bridge span, and a dashed line goes on across country to the flag. From the arrow to the nearest road, dashed too. Redrawn 4 times a second, so it follows the player. The distance in the top bar is all of it. |
| (next build) Looking down zooms in on the phone too much | Held nearer, it needs less: the view narrows to 0.85 of its width when looking down at it (`PhoneHandset.ReadZoom`; was 0.52). |
| (next build) It shows one straight line, not the way along the road | In the built game the broken bridge's span measured most of the map: its models are static, and static batching gives each the whole scene's combined mesh, so every road near the player counted as the missing span and only the straight leg was left. The span is now measured from its box colliders (unaffected by batching, readable while switched off), once when the scene loads, and a measured gap over `RoadNetwork.GapMaxSize` (150 m) is ignored with a warning. Checked offline on Map_Demo's baked roads: from the depot the way runs 1.2 km by road to the river bank by the washout, then 1.3 km across country to the mast, which no road on the depot side reaches while the bridge is out. |

## Tuning Knobs

`Phone.MapSpans`, `Phone.MapRedraw`; `PhoneHandset.ReadReach`, `RoadNetwork.DeadEndClear`; `RenderBudget.Level.Splits`, `.SunNormalBias`; `Level.DrawDistance`, `RenderBudget.FogClosure`, `FogAbove`; the HDRP assets' `directionalShadowsDepthBits`.

## Acceptance Criteria

- [ ] No glowing line on the road anywhere.
- [ ] Phone > MAP shows the roads round the player, the arrow turns with the player and moves as they drive.
- [ ] With a story step running, the way to it is drawn thick from the player's road to the flag, never over the broken bridge; the top bar names the place and the distance.
- [ ] The zoom steps 250 m → 600 m → 1.5 km → ALL and back.
- [ ] On every level the far hills fade into the fog and the sky; no hard edge where the world stops drawing, also on high ground.
- [ ] Performant runs at least as fast as before in the open (fewer far hills and far-forest cards drawn).
- [ ] On Performant, open ground near the player shows no dark blotches in low sun; the shadows of the hut, trucks and canopy are still there.

Not checked in play: built without the editor, checked by the off-Unity compile and a batch-mode build.
