"""Extract the vertical window bays from the project's GIS OBJ files for Unity."""
from pathlib import Path
import struct

root = Path(__file__).resolve().parents[2] / "Assets/Resources/Biomes/ManhattanGIS"
records = []
for path in sorted((root / "Meshes").glob("SM_GIS_Bldg_*.obj")):
    index = int(path.stem.split("_")[-1])
    vertices, uvs, normals = [], [], []
    for line in path.read_text().splitlines():
        parts = line.split()
        if not parts:
            continue
        if parts[0] in ("v", "vt", "vn"):
            dest = {"v": vertices, "vt": uvs, "vn": normals}[parts[0]]
            dest.append(tuple(map(float, parts[1:])))
        elif parts[0] == "f" and len(parts) == 5:
            face = [tuple(int(i)-1 for i in token.split("/")) for token in parts[1:]]
            nx, ny, nz = normals[face[0][2]]
            if abs(ny) > .01:
                continue
            face.sort(key=lambda p: uvs[p[1]][::-1])
            a, b, _, c = face
            u, v = uvs[a[1]]
            right, top = uvs[c[1]]
            if v < .25 or top-v < .10 or right-u < .12:
                continue
            # Unity's OBJ importer converts the file to left-handed coordinates.
            x, y, z = vertices[a[0]]
            if y > 45:
                continue
            bx, _, bz = vertices[b[0]]
            records.append(struct.pack("<B12f", index, -x, y, z, -bx, vertices[c[0]][1],
                                       bz, -nx, nz, u, v, right, top))

assert records
(root / "WindowBays.bytes").write_bytes(b"NYW1" + b"".join(records))
print(len(records), "wall panels")
