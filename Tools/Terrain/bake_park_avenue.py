"""Bake the Park Avenue corridor from NYC Open Data (no runtime network needed).
python Tools/Terrain/bake_park_avenue.py --fetch
https://data.cityofnewyork.us/dataset/Centerline/inkn-q76z
https://data.cityofnewyork.us/City-Government/BUILDING/5zhs-2jue
"""
from pathlib import Path
import json
import math
import struct
import sys
from collections import Counter
from urllib.request import Request, urlopen
from urllib.parse import urlencode
from urllib.request import urlretrieve

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "Logs"
OUT = ROOT / "Assets/Resources/Biomes/Routes/park_avenue.bytes"
BOX = "within_box(the_geom,40.798,-73.987,40.748,-73.937)"


def rows(name, dataset, select, where, order):
    file = CACHE / ("Park" + name + ".json")
    if "--fetch" in sys.argv:
        CACHE.mkdir(exist_ok=True)
        params = urlencode({"$select": select, "$where": BOX + " AND " + where,
                            "$limit": 30000, "$order": order})
        urlretrieve(f"https://data.cityofnewyork.us/resource/{dataset}.json?{params}", file)
    result = json.loads(file.read_text())
    assert 0 < len(result) < 30000
    return result


def places(project, x, z):
    """Use --places [--fetch] for the separate ODbL business extract."""
    cache = CACHE / "ParkPlaces.json"
    if "--fetch" in sys.argv:
        box = "(40.753,-73.978,40.789,-73.948);"
        filters = ['nwr["shop"]', 'nwr["amenity"~"^(bank|atm|cafe|restaurant|fast_food|pharmacy|bar|ice_cream)$"]',
                   'nwr["tourism"="hotel"]', 'nwr["office"]', 'node["railway"="subway_entrance"]']
        query = "[out:json][timeout:55];(" + "".join(f+box for f in filters) + ");out center;"
        url = "https://overpass-api.de/api/interpreter?" + urlencode({"data": query})
        with urlopen(Request(url, headers={"User-Agent": "RoadRageUnity/1.0 (Park Avenue scenery importer)"}), timeout=80) as response:
            data = json.load(response)
        assert "remark" not in data
        cache.write_text(json.dumps(data))
    data = json.loads(cache.read_bytes())
    assert "remark" not in data
    rows_out = []
    for obj in data["elements"]:
        loc = obj.get("center", obj)
        lateral, along = project([[loc["lon"],loc["lat"]]])[0]
        lateral -= np.interp(along,z,x)
        if abs(lateral) > 60 or not 0 <= along < z[-1]:
            continue
        tags = obj["tags"]
        kind = {"bank":"Bank","atm":"Bank","pharmacy":"Pharmacy","cafe":"Cafe",
                "restaurant":"Dining","fast_food":"Dining","bar":"Dining","ice_cream":"Cafe"}.get(tags.get("amenity"))
        if not kind:
            kind = ("Subway" if tags.get("railway") == "subway_entrance" else
                    "Hotel" if tags.get("tourism") == "hotel" else
                    "Retail" if "shop" in tags else "Office")
        rows_out.append((along,lateral,kind,obj["type"],obj["id"]))
    print(Counter(row[2] for row in rows_out))
    print([row for row in rows_out if row[2]=="Subway"])
    assert rows_out
    body = "".join(f"{a:.2f},{b:.2f},{k},{t},{i}\n" for a,b,k,t,i in sorted(rows_out))
    OUT.with_name("park_places.csv").write_text("along_m,lateral_m,category,osm_type,osm_id\n"+body, encoding="utf8")


def bake():
    roads = rows("Roads", "inkn-q76z", "the_geom,physicalid,full_street_name,streetwidth",
                 "boroughcode='1' AND (street_name='PARK' OR full_street_name like 'E % ST')", "physicalid")
    # Two carriageways. Average their common nodes with each cross street.
    def ends(row):
        return {tuple(p) for line in row["the_geom"]["coordinates"] for p in (line[0], line[-1])}
    park = set().union(*(ends(r) for r in roads if r["full_street_name"] == "PARK AVE"))
    intersections, widths = [], []
    for number in range(46, 97):
        cross = [r for r in roads if r["full_street_name"].split() == ["E", str(number), "ST"]]
        pair = set().union(*map(ends, cross)) & park
        assert len(pair) == 2, number
        intersections.append(np.mean(sorted(pair), axis=0))
        widths.append(np.median([float(r.get("streetwidth") or 32) for r in cross])*.3048)

    # Local tangent plane about Midtown (WGS84 radii of curvature).
    lat = math.radians(np.mean(intersections, axis=0)[1])
    e2 = .00669437999
    k = 1 - e2 * math.sin(lat)**2
    scale = np.radians(6378137) * np.array([math.cos(lat)/math.sqrt(k), (1-e2)/k**1.5])
    north = (intersections[-1]-intersections[0])*scale
    north /= np.linalg.norm(north)
    basis = np.array([[north[1], -north[0]], north]).T

    def project(coords):
        return ((np.array(coords)[:, :2]-intersections[0])*scale) @ basis

    x, z = project(intersections).T
    if "--places" in sys.argv:
        return places(project, x, z)
    where = "height_roof > 0 AND bin between 1000000 and 1999999"
    footprints = rows("Buildings", "5zhs-2jue", "the_geom,height_roof,doitt_id,bin", where, "doitt_id")
    dates = rows("Years", "5zhs-2jue", "construction_year,ground_elevation,doitt_id", where, "doitt_id")
    years = {r["doitt_id"]: int(float(r.get("construction_year") or 0)) for r in dates}
    assert np.all(np.diff(z) > 50)
    print("Length", z[-1], "centreline deviations", x.min(), x.max())
    output = []
    for r in footprints:
        height = float(r["height_roof"])*.3048
        if height < 3 or height > 600:
            continue
        for poly in r["the_geom"]["coordinates"]:
            ring = project(poly[0][:-1])
            if len(ring) < 3:
                continue
            lateral, along = ring.mean(axis=0)
            if not 0 <= along < z[-1] or abs(lateral) > (610 if height >= 85 else 235):
                continue
            # Only the alignment of the avenue is straightened, with a rigid
            # translation per building to preserve the surveyed footprint.
            ring[:, 0] -= np.interp(along, z, x)
            near = (ring[:, 0] * np.sign(lateral)).min()
            if near < 16.5:
                print("clearance", r["bin"], round(near, 1), round(along), round(height))
                continue
            key = int(r["doitt_id"])
            output.append((along, key, height, years.get(r["doitt_id"], 0), ring))
    output.sort(key=lambda b: b[0])
    assert len(output) > 400
    # The two end intersections coincide in the endless route. Reject a
    # changed dataset that would place a building across the join.
    for _, key, _, _, ring in output:
        assert np.isfinite(ring).all() and 0 <= ring[:, 1].min() and ring[:, 1].max() <= z[-1], key
    assert np.all(np.diff(z) > (np.array(widths[:-1])+widths[1:])*.5 + 9.6)
    print("buildings", len(output), "frontage", sum(abs(r[:, 0]).min() < 40 for *_, r in output),
          "tallest", max(h for _, _, h, _, _ in output),
          "year known", sum(1800 <= y <= 2030 for _, _, _, y, _ in output))
    OUT.parent.mkdir(parents=True, exist_ok=True)
    with OUT.open("wb") as out:
        out.write(struct.pack("<4sII", b"PA01", len(z), len(output)))
        out.write(np.column_stack((z, widths)).astype("<f4").tobytes())
        for along, key, height, year, ring in output:
            out.write(struct.pack("<iffHH", key, along, height, year, len(ring)))
            out.write(ring.astype("<f4").tobytes())


if __name__ == "__main__":
    bake()
