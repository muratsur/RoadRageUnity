# Driving the New York branches

The Windows build uses the same player, camera and odometer on each branch.
Keep the throttle pressed. Queue a turn with Q or E, the left or right shoulder
button, or a tap on the route prompt. Repeat the selection to cancel before the
bend. Steering still moves the car across the street. The game limits speed
and guides the turn through the junction.

| Main route | Entry | Connecting avenue | Return |
| --- | --- | --- | --- |
| Manhattan, Park Avenue | E 48th through E 92nd, left or right | Madison on the left, Lexington on the right | Select a later cross street toward Park or continue to E 93rd |
| FDR southbound | Exit 15, right to E 107th | First Avenue | E 106th, E 105th or E 102nd, then the E 102nd entrance |
| FDR biome, West Side | W 45th through W 52nd, right | Eleventh Avenue | A later connected street through W 54th, skipping W 53rd |

This is a forward arcade network. The route follows selected junctions with
smoothed turns. It does not enforce one-way rules or provide free roaming.
Main-road collision checks pause during branches. Main traffic stays on its
own route. Reaching the last connected street triggers the return automatically.

## Map source and bake

[NYC Open Data street centerlines](https://data.cityofnewyork.us/d/inkn-q76z)
provide street names, endpoints and connections. Run
`python Tools/Terrain/bake_side_streets.py --fetch` from the project root
with NumPy installed. Omit the flag to reuse the two survey files in Logs.
The bake validates connected paths, projects the endpoints against the existing
Park Avenue and FDR surveys, and writes StreetMap.Generated.cs. Runtime play
works offline. The streets use simplified block geometry and arcade lane widths.

## Windows smoke tests

For a development capture use `-autodrive -shot=<absolute-png-path> -shotevery=2.5`
with one row of arguments below. Check the player log for RR_STREET enter,
return and rejoined, in that order. The sidetest option queues one branch
and selects its first return. Omit it for manual input.

| Arguments | Expected route |
| --- | --- |
| `-biome=manhattan -startkm=0.070 -sidetest=left -runsec=48` | Madison to E 49th |
| `-biome=manhattan -startkm=0.072 -sidetest=right -runsec=48` | Lexington to E 49th |
| `-biome=fdr -startkm=0.900 -sidetest=right -runsec=86` | Exit 15 to E 106th to the E 102nd entrance |
| `-biome=fdr -startkm=20.850 -sidetest=right -runsec=55` | W 45th to Eleventh to W 46th |
