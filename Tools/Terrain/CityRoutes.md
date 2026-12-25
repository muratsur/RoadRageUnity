# City routes

Choose Detroit 8 Mile, Camden Broadway or St. Louis Grand under Biomes. The Windows launchers in Build/Windows pass `-biome=detroit`, `-biome=camden` or `-biome=stlouis`. Use `-daytime=dusk` for the evening lighting test.

Run `python Tools/Terrain/build_city_routes.py` from the project root with NumPy and Pillow installed. The tool caches route geometry and elevation tiles under Logs/USCityData. It projects each street onto its principal direction, filters out map jitter and limits bends and grades. Gameplay follows an out-and-back route on a single playable street. The St. Louis route ends before the detour onto Giles Avenue.

In a manual Windows update, copy Assets/StreamingAssets/CityRoutes to RoadRage_Data/StreamingAssets and deploy the corresponding Assembly-CSharp.dll.

Road Rage    /    Detroit, Camden and St. Louis

Road geometry © OpenStreetMap contributors, licensed under ODbL 1.0.
https://www.openstreetmap.org/copyright
Driving routes provided by OSRM, https://project-osrm.org/
Elevation from AWS Terrain Tiles (Terrarium), Tilezen and USGS.
https://github.com/tilezen/joerd/blob/master/docs/attribution.md

The corridors follow an adapted road profile. Buildings, side streets, signs, rival crews,
incidents and enforcement are fictional. These scenes do not depict actual crimes,
residents, businesses or reported crime rates.
