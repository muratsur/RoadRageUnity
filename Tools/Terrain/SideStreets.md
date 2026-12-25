# New York street scenery

Manhattan and FDR Drive each have a single playable route. Cross streets,
parallel avenues and ramps are scenery. The player follows the main road
through each junction using the normal lane controls, camera and collisions.
The direction fields in the survey are used for pavement markings.

## Map source and bake

[NYC Open Data street centerlines](https://data.cityofnewyork.us/d/inkn-q76z)
provide street names, endpoints and connections. Run
`python Tools/Terrain/bake_side_streets.py --fetch` from the project root
with NumPy installed. Omit the flag to reuse the two survey files in Logs.
The bake validates connected paths, projects the endpoints against the existing
Park Avenue and FDR surveys, and writes StreetMap.Generated.cs. Runtime play
works offline. The streets use simplified block geometry and arcade lane widths.

## Windows smoke tests

Drive past East 48th Street on Park Avenue, Exit 15 on FDR Drive and West
45th Street on the West Side. Check that no turn prompt appears, that the
camera stays on the main route and that the stage clock advances normally.
