"""Bake a distant East River layer with NumPy. Run from the project root:
python Tools/Terrain/bake_east_river.py [--fetch] [--infill]

NYC Open Data, OTI Building Footprints and DCP Borough Boundaries (water excluded).
https://data.cityofnewyork.us/City-Government/BUILDING/5zhs-2jue
https://data.cityofnewyork.us/City-Government/Borough-Boundaries/gthc-hcne
FDR centreline derived from OpenStreetMap contributors (ODbL), see fetch_fdr.py.
"""
import json
import math
from pathlib import Path
import struct
import sys
from urllib.parse import urlencode
from urllib.request import urlretrieve

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "Logs"
ROUTES = ROOT / "Assets/Resources/Biomes/Routes"
SCALE = [111320 * math.cos(math.radians(40.75)), 111050]
BOXES = {"Brooklyn": (3, "40.74,-74.012,40.685,-73.95"),
         "Queens": (4, "40.8,-73.972,40.735,-73.90")}


def fetch():
    CACHE.mkdir(exist_ok=True)
    api = "https://data.cityofnewyork.us/resource/"
    urlretrieve(api + "gthc-hcne.geojson", CACHE / "NYCBoroughs.geojson")
    for borough, (code, box) in BOXES.items():
        for suffix, threshold in [("", 95), ("Near", 50)]:
            bounds = box.replace("40.685", "40.695") if suffix else box
            query = urlencode({"$select": "the_geom,height_roof,doitt_id,bin",
                               "$where": f"within_box(the_geom,{bounds}) AND height_roof > {threshold} "
                                         f"AND bin between {code}000000 and {code}999999",
                               "$limit": 20000, "$order": "doitt_id"})
            urlretrieve(api + "5zhs-2jue.json?" + query, CACHE / f"{borough}{suffix}Structures.json")


def low_rises(borough, code, box):
    path = CACHE / f"{borough}LowStructures.json"
    if "--fetch" in sys.argv:
        bounds = box.replace("40.685", "40.695")
        if borough == "Queens":
            bounds = "40.800,-73.972,40.735,-73.914"
        query = urlencode({"$select": "the_geom,height_roof,doitt_id,bin",
                           "$where": f"within_box(the_geom,{bounds}) AND height_roof between 27 and 50 "
                                     f"AND bin between {code}000000 and {code}999999",
                           "$order": "doitt_id", "$limit": 40000})
        urlretrieve("https://data.cityofnewyork.us/resource/5zhs-2jue.json?" + query, path)
    rows = json.loads(path.read_bytes())
    assert 0 < len(rows) < 40000
    return rows


def bake():
    infill = "--infill" in sys.argv
    route = np.loadtxt(Path(__file__).with_name("fdr_realmap.csv"), delimiter=",", skiprows=1)
    route = route[route[:, 0] <= 13700]
    game = np.fromfile(ROUTES / "fdr.bytes", dtype="<f4", offset=12).reshape(-1, 2)
    # A single south-west axis keeps blocks in order around bends. A nearest-road
    # projection per vertex would split towers between two distant road segments.
    forward = np.array([-.5, -math.sqrt(.75)])
    axes = np.array([[forward[1], -forward[0]], forward]).T
    road = (route[:, 1:3] - route[0, 1:3]) @ axes
    # Smooth out short reversals at ramps in the reference polyline.
    keep = np.r_[True, np.diff(np.maximum.accumulate(road[:, 1])) > 0]
    z = np.arange(0, 13701, 25)
    along = np.interp(z, route[keep, 0], road[keep, 1])
    offset = np.interp(z, np.arange(len(game))*4, game[:, 0]) - np.interp(z, route[:, 0], road[:, 0])
    offset = np.convolve(np.pad(offset, 10, mode="edge"), np.ones(21)/21, mode="valid")

    def project(points):
        return (np.asarray(points)[:, :2]*SCALE - route[0, 1:3]) @ axes

    # Scan west-facing sections of the main land masses. Ignore outlying islands;
    # they already exist in the terrain.
    bank = np.full(len(z), -np.inf)
    for feature in json.loads((CACHE / "NYCBoroughs.geojson").read_text())["features"]:
        if feature["properties"]["boroname"] not in BOXES:
            continue
        x, y = project(max(feature["geometry"]["coordinates"], key=lambda p: len(p[0]))[0]).T
        for k, row in enumerate(along):
            cuts = np.flatnonzero((y[:-1] > row) != (y[1:] > row))
            edges = x[cuts] + (row-y[cuts]) * np.diff(x)[cuts] / np.diff(y)[cuts]
            if len(edges):
                bank[k] = max(bank[k], max(edges) + offset[k])
    index = np.isfinite(bank)
    bank = np.interp(z, z[index], bank[index])
    # Suppress isolated piers and sudden jumps across the mouth of an inlet.
    bank = np.median(np.lib.stride_tricks.sliding_window_view(np.pad(bank, 3, mode="edge"), 7), axis=1)
    bank = np.convolve(np.pad(bank, 3, mode="edge"), np.ones(7)/7, mode="valid")
    game_x = np.interp(z, np.arange(len(game))*4, game[:, 0])
    bank = np.minimum(bank, game_x-390)
    towers = []
    for borough in BOXES:
        rows = {}
        for suffix in ("", "Near"):
            page = json.loads((CACHE / f"{borough}{suffix}Structures.json").read_text())
            assert len(page) < 20000, "Fetch additional pages before baking"
            rows.update((row["doitt_id"], row) for row in page)
        before = len(towers)
        if infill:
            rows.update((r["doitt_id"], r) for r in low_rises(borough, *BOXES[borough]))
        for row in rows.values():
            for polygon in row["the_geom"]["coordinates"]:
                ring = project(polygon[0][:-1])
                if len(ring) < 3:
                    continue
                x, y = ring.mean(axis=0)
                if not along[0] < y < along[-1]:
                    continue
                d = np.interp(y, along, z)
                dist = np.linalg.norm(road-[x, y], axis=1).min()
                height = float(row["height_roof"])*.3048
                existing = height > 50*.3048 and dist <= 3350 and (height > 95*.3048 or dist <= 1550)
                if existing == infill:
                    continue
                # Rigid translation per footprint preserves the block's original shape.
                ring += [np.interp(d, z, offset), d-y]
                shift = (ring[:, 0]-np.interp(ring[:, 1], z, bank)).max()+6
                if shift > 95:
                    continue
                ring[:, 0] -= max(0, shift)
                if infill:
                    # Only keep small buildings near the shore. The second
                    # tier adds inland blocks hidden by the old range cutoff.
                    depth = np.interp(d, z, bank) - ring[:, 0].mean()
                    if depth > (410 if height <= 15.24 else 1150):
                        continue
                    # A lot of cornice and yard detail is subpixel across the water.
                    if len(ring) > 6:
                        edges = np.roll(ring, -1, axis=0)-ring
                        v = edges[np.argmax(np.linalg.norm(edges, axis=1))]
                        if np.linalg.norm(v) < 1:
                            continue
                        x0, y0 = v/np.linalg.norm(v)
                        basis = np.array([[x0, -y0], [y0, x0]])
                        uv = ring @ basis
                        (l,b),(r,t) = uv.min(axis=0), uv.max(axis=0)
                        if (r-l)*(t-b) < 65:
                            continue
                        ring = np.array([[l,b],[l,t],[r,t],[r,b]]) @ basis.T
                towers.append((height, ring))
        print(borough, len(towers)-before)
    assert np.isfinite(bank).all() and len(towers) > 100
    if infill:
        with (ROOT/"Assets/StreamingAssets/EastRiverBlocks.bytes").open("wb") as out:
            out.write(struct.pack("<4sI", b"NYB1",len(towers)))
            for height, ring in towers:
                out.write(struct.pack("<fH",height,len(ring)))
                out.write(ring.astype("<f4").tobytes())
        return
    print("bank distances", (game_x-bank)[::40].astype(int))
    print("tallest", [(round(h), r.mean(axis=0).astype(int).tolist())
                       for h, r in sorted(towers, key=lambda t: -t[0])[:5]])
    with (ROUTES / "fdr_east_river.bytes").open("wb") as out:
        out.write(struct.pack("<4sII", b"NYE1", len(z), len(towers)))
        out.write(np.column_stack((bank, z)).astype("<f4").tobytes())
        for height, ring in towers:
            out.write(struct.pack("<fH", height, len(ring)))
            out.write(ring.astype("<f4").tobytes())


if __name__ == "__main__":
    if "--fetch" in sys.argv:
        fetch()
    bake()
