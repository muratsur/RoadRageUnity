import os
import math
import bpy
from mathutils import Vector, Euler

MESH_DIR = r"C:\Users\Murat\Projects\RoadRageUnity\Assets\Resources\Biomes\CitySampleNYC\Meshes"

# Props that should keep their XY pole origin at (0,0) and orient their overhanging arm along +Y_b
OVERHANG_POLES = {
    "SM_StreetLamp_A_Pole_Large",
    "SM_StreetLamp_A_StopLight_A",
    "SM_StreetLamp_B",
    "SM_StreetLamp_Tall_Single",
    "SM_TrafficLight_A",
}

# Props that should keep their XY pole origin at (0,0) without rotating
CENTERED_POLES = {
    "SM_StreetLamp_Tall_Double",
    "SM_StopSign_A",
    "SM_BusStopSign_A",
}


def canonical_material_name(stem: str, idx: int, total: int, raw_name: str, poly_count: int) -> str:
    low = raw_name.lower()
    is_veh = stem.startswith("SM_veh")

    if stem == "SM_Aspen_Tree_01":
        if "aspen_tree_lit" in low or "leaf" in low or "leaves" in low or idx == 1:
            return "aspen_tree_lit"
        return "aspen_tree_bark"

    if stem == "SM_Sidewalk_6_3_A":
        return "sidewalk_concrete"

    if stem == "SM_ROAD_27_3_0_27_crosswalk":
        return "crosswalk"

    if is_veh:
        # Last two slots on all 7 CitySample vehicles are tire & rim
        if idx >= total - 2:
            # Between the last two slots, one is tire rubber and one is chrome rim
            if idx == total - 2:
                return "veh_tire"
            else:
                return "veh_rim"
        if poly_count <= 20 and ("brass_3" in low or "brass_11" in low or "vehicle10_14" in low or "vehicle12_7" in low or "vehicle01_14" in low or idx in (3, 7, 14)):
            return "veh_licenseplate"
        if "chrome" in low:
            return "veh_rim"
        if "paintedmetal" in low or "carpaint" in low or "metal_brass" in low or (stem == "SM_vehVan_vehicle01" and low == "m_bldg_metal_brushed") or idx == 0:
            return "veh_carpaint"
        if "concrete_smooth" in low or "metal_rough" in low or "metal_black" in low:
            return "veh_trim_dark"
        if idx in (4, 5) and "metal_brushed" in low:
            return "veh_light"
        return "veh_window"

    if "busstopad" in low or "standingsignad_a02" in low or "standingsignad_a03" in low or "advertisment" in low or "ad_atlas" in low:
        return "advertisment"
    if "glass" in low:
        return "prop_glass"
    if "emissive" in low or "trafficlight_lights" in low or "streetlight" in low:
        return "emissive"
    if "scaffolding" in low:
        return "scaffolding"
    if "umbra" in low:
        return "umbra"
    if "stonetable" in low:
        return "cafe_stone"
    if "newsstand" in low or "newsbooth" in low or "bench" in low or "streetsign" in low:
        return "newsstand_green"
    if "cone" in low:
        return "safety_orange"
    if "barricade" in low:
        return "taxi_yellow"
    if "stopsign" in low or "firehydrant" in low:
        return "sedan_red"
    if "busstopsign" in low or "newsdispenser" in low:
        return "sedan_blue"
    if "manhole" in low or "sewer" in low:
        return "manhole_iron"
    return "black_iron"


def process_fbx(fbx_path: str):
    stem = os.path.splitext(os.path.basename(fbx_path))[0]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        print(f"[WARN] No mesh in {stem}")
        return

    # Pick LOD0 (or highest vertex count mesh)
    lod0 = None
    for m in meshes:
        if "LOD0" in m.name:
            lod0 = m
            break
    if lod0 is None:
        meshes.sort(key=lambda o: len(o.data.vertices), reverse=True)
        lod0 = meshes[0]

    # Unparent LOD0 and keep world transform
    bpy.ops.object.select_all(action="DESELECT")
    lod0.select_set(True)
    bpy.context.view_layer.objects.active = lod0
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")

    # Delete all other objects
    for o in list(bpy.context.scene.objects):
        if o != lod0:
            bpy.data.objects.remove(o, do_unlink=True)

    lod0.name = stem
    lod0.data.name = stem

    # Apply existing object transforms so vertices are in clean Blender Z-up meters
    bpy.ops.object.select_all(action="DESELECT")
    lod0.select_set(True)
    bpy.context.view_layer.objects.active = lod0
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Measure bounds in Blender Z-up space
    verts = [v.co for v in lod0.data.vertices]
    xs = [v.x for v in verts]
    ys = [v.y for v in verts]
    zs = [v.z for v in verts]
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    dx = max_x - min_x
    dy = max_y - min_y
    dz = max_z - min_z

    if stem in OVERHANG_POLES:
        # Find which direction (-X, +X, -Y, +Y) the cantilever arm extends furthest from the pole at (0,0)
        extents = [
            (abs(max_y), 0.0),           # already along +Y
            (abs(min_y), math.pi),       # along -Y -> rotate 180 deg
            (abs(max_x), math.pi * 0.5), # along +X -> rotate +90 deg around Z so +X becomes +Y
            (abs(min_x), -math.pi * 0.5) # along -X -> rotate -90 deg around Z so -X becomes +Y
        ]
        extents.sort(key=lambda item: item[0], reverse=True)
        rot_z = extents[0][1]
        if abs(rot_z) > 1e-4:
            lod0.rotation_euler = Euler((0.0, 0.0, rot_z), "XYZ")
            bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
        # Only ground min_z to 0; keep pole base at X=0, Y=0
        verts = [v.co for v in lod0.data.vertices]
        min_z = min(v.z for v in verts)
        for v in lod0.data.vertices:
            v.co.z -= min_z
    elif stem in CENTERED_POLES:
        verts = [v.co for v in lod0.data.vertices]
        min_z = min(v.z for v in verts)
        for v in lod0.data.vertices:
            v.co.z -= min_z
    else:
        # For elongated props/sidewalks/shelters/scaffolding (except crosswalk which spans across road),
        # ensure the longer horizontal axis is along X_b so it matches vehicles & benches!
        if stem != "SM_ROAD_27_3_0_27_crosswalk" and dy > dx * 1.15:
            lod0.rotation_euler = Euler((0.0, 0.0, math.pi * 0.5), "XYZ")
            bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
        verts = [v.co for v in lod0.data.vertices]
        xs = [v.x for v in verts]
        ys = [v.y for v in verts]
        zs = [v.z for v in verts]
        cx = 0.5 * (min(xs) + max(xs))
        cy = 0.5 * (min(ys) + max(ys))
        min_z = min(zs)
        for v in lod0.data.vertices:
            v.co.x -= cx
            v.co.y -= cy
            v.co.z -= min_z

    lod0.data.update()

    # Count polygons per material slot and rename slots to canonical names
    poly_counts = [0] * max(1, len(lod0.data.materials))
    for p in lod0.data.polygons:
        if 0 <= p.material_index < len(poly_counts):
            poly_counts[p.material_index] += 1

    total_mats = len(lod0.data.materials)
    canon_names = []
    for i, mat in enumerate(lod0.data.materials):
        raw = mat.name if mat else "none"
        cname = canonical_material_name(stem, i, total_mats, raw, poly_counts[i])
        if mat:
            mat.name = cname
        canon_names.append(cname)

    # Re-measure final Blender Z-up bounds
    verts = [v.co for v in lod0.data.vertices]
    xs = [v.x for v in verts]
    ys = [v.y for v in verts]
    zs = [v.z for v in verts]

    # Export clean single-mesh Y-up FBX for Unity
    bpy.ops.object.select_all(action="DESELECT")
    lod0.select_set(True)
    bpy.context.view_layer.objects.active = lod0
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
    )
    print(
        f"[OK] {stem:32s} | X=[{min(xs):6.2f},{max(xs):6.2f}] Y=[{min(ys):6.2f},{max(ys):6.2f}] Z=[{min(zs):5.2f},{max(zs):5.2f}] | mats={ sorted(set(canon_names)) }"
    )


def main():
    files = sorted(f for f in os.listdir(MESH_DIR) if f.lower().endswith(".fbx"))
    print(f"Normalizing {len(files)} CitySampleNYC FBX files...")
    for fname in files:
        process_fbx(os.path.join(MESH_DIR, fname))


if __name__ == "__main__":
    main()
