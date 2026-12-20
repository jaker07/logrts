"""Turns a generated model into game assets. Runs inside Blender:

    blender --background --factory-startup --python tools/assets/cleanup.py -- veh_mbt_heavy

Step 1 (only if there is no work file yet, or with --redo) reads art/raw/<id>/model.glb, turns it to face
forward, scales it to the size in the game data, stands it on the ground, and saves art/work/<id>.blend.
The manual turret and barrel step is done in that file.

Step 2 reads the work file and writes <id>_lod0..2.glb and <id>.json to game/assets/models/.

Options: --redo, --yaw=DEGREES, --raw=FILE, --work=FILE, --out=DIR
"""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.geometry import convex_hull_2d
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / "game" / "data"
CELL = 8.0  # MapState.CellSize
LODS = (1.0, 0.4, 0.15)
PARTS = ("turret", "barrel")
SOCKETS = ("muzzle_", "exhaust_", "cargo_", "smoke_", "hit_", "rotor_")


def load_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def meshes():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def part_of(obj):
    return next((p for p in PARTS if obj.name.lower().startswith(p)), "hull")


def bounds(objects):
    points = [o.matrix_world @ v.co for o in objects for v in o.data.vertices]
    low = Vector(min(p[i] for p in points) for i in range(3))
    high = Vector(max(p[i] for p in points) for i in range(3))
    return low, high


def activate(obj, others=()):
    bpy.ops.object.select_all(action="DESELECT")
    for o in (obj, *others):
        o.select_set(True)
    bpy.context.view_layer.objects.active = obj


def bake_transforms(objects):
    """Puts every vertex in world space, with no parents and identity transforms."""
    for o in objects:
        world = o.matrix_world.copy()
        o.parent = None
        o.data = o.data.copy()
        o.data.transform(world)
        o.matrix_world = Matrix.Identity(4)
    bpy.context.view_layer.update()


def prepare(asset, raw, work, yaw):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(raw), merge_vertices=True)
    bpy.context.view_layer.update()
    objects = meshes()
    if not objects:
        sys.exit(f"{raw} holds no meshes")
    bake_transforms(objects)
    for o in [o for o in bpy.context.scene.objects if o.type != "MESH" and not o.name.startswith(SOCKETS)]:
        bpy.data.objects.remove(o)

    # Keep parts that already have names; everything else is one hull.
    rest = [o for o in meshes() if part_of(o) == "hull"]
    if rest:
        if len(rest) > 1:
            activate(rest[0], rest[1:])
            bpy.ops.object.join()
        rest[0].name = "hull"

    turn = Matrix.Rotation(math.radians(yaw), 4, "Z")
    for o in meshes():
        o.data.transform(turn)

    if asset.get("splitTurret"):
        split_turret()

    low, high = bounds(meshes())
    extent = high - low
    if asset["kind"] == "unit":
        width, _, length = next(u for u in load_json(DATA / "units.json") if u["id"] == asset["def"])["size"]
        factor = length / extent.y
        if extent.x * factor > width * 1.25:
            factor = width * 1.25 / extent.x
    else:
        cells = next(b for b in load_json(DATA / "buildings.json") if b["id"] == asset["def"])["size"]
        factor = min((cells[0] * CELL - 1) / extent.x, (cells[1] * CELL - 1) / extent.y)
    place = Matrix.Scale(factor, 4) @ Matrix.Translation((-(low.x + high.x) / 2, -(low.y + high.y) / 2, -low.z))
    for o in meshes():
        o.data.transform(place)

    if asset.get("cargoBed"):
        add_cargo_socket()

    work.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(work))
    print(f"wrote {work} (scaled by {factor:.3f})")


def split_turret():
    """Does the manual turret step for models built from separate pieces: the pieces above the hull deck and near
    the biggest one become the turret, the longest reaching one the barrel. Both are turned to face forward and
    the barrel is seated against the turret. Check the result in the work file; redo it by hand if it's wrong."""
    hull = next(o for o in meshes() if o.name == "hull")
    activate(hull)
    bpy.ops.mesh.separate(type="LOOSE")
    pieces = [(o, *bounds([o])) for o in meshes()]
    size = lambda p: (p[2].x - p[1].x) * (p[2].y - p[1].y)
    deck = max(pieces, key=size)[2].z
    upper = [p for p in pieces if (p[1].z + p[2].z) / 2 > deck]
    if not upper:
        print("turret: nothing found above the deck, left whole")
        activate(meshes()[0], meshes()[1:])
        bpy.ops.object.join()
        meshes()[0].name = "hull"
        return
    body = max(upper, key=size)
    pivot = (body[1] + body[2]) / 2
    flat = lambda v: Vector((v.x - pivot.x, v.y - pivot.y, 0))
    reach = lambda p: max(flat(p[0].matrix_world @ v.co).length for v in p[0].data.vertices)
    barrel = max(upper, key=reach)
    # A piece turns with the turret if it sits within the turret's outline, or nearby and well above the deck
    # (stowage racks hang off the sides). Low pieces elsewhere are fittings on the hull deck and must stay put.
    outline = [Vector((v.x, v.y)) for v in (body[0].matrix_world @ v.co for v in body[0].data.vertices)]
    ring = [outline[i] for i in convex_hull_2d(outline)]
    edges = list(zip(ring, ring[1:] + ring[:1]))
    winding = 1 if sum(a.cross(b) for a, b in edges) > 0 else -1
    margin = 0.08 * (body[2].x - body[1].x)

    def on_turret(point):
        return all(winding * (b - a).normalized().cross(point - a) > -margin for a, b in edges if (b - a).length > 1e-6)

    radius = 0.75 * max(body[2].x - body[1].x, body[2].y - body[1].y)

    def belongs(p):
        center = (p[1] + p[2]) / 2
        hanging = center.z > deck + 0.25 * (body[2].z - deck) and flat(center).length < radius
        return on_turret(center.to_2d()) or hanging

    turret = [p for p in upper if p[0] != barrel[0] and belongs(p)]

    points = [barrel[0].matrix_world @ v.co for v in barrel[0].data.vertices]
    tip = max(points, key=lambda v: flat(v).length)
    breech = min(points, key=lambda v: flat(v).length)
    aim = flat(tip) - flat(breech)
    turn = math.radians(90) - math.atan2(aim.y, aim.x)
    about = Matrix.Translation(pivot) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Translation(-pivot)
    for p in [barrel, *turret]:
        p[0].data.transform(about)
    bpy.context.view_layer.update()

    # Seat the barrel: centered on the turret, its rear just inside the turret's front.
    low, high = bounds([barrel[0]])
    front = bounds([body[0]])[1].y
    overlap = 0.1 * (body[2].y - body[1].y)  # the model isn't scaled yet, so this is relative to the turret
    barrel[0].data.transform(Matrix.Translation((pivot.x - (low.x + high.x) / 2, front - overlap - low.y, 0)))

    def merge(objects, name):
        if len(objects) > 1:
            activate(objects[0], objects[1:])
            bpy.ops.object.join()
        objects[0].name = name

    chosen = {barrel[0], *(p[0] for p in turret)}
    merge([p[0] for p in pieces if p[0] not in chosen], "hull")
    merge([p[0] for p in turret], "turret")
    barrel[0].name = "barrel"
    print(f"turret: {len(turret)} pieces, turned {math.degrees(turn):.0f} degrees to face forward")


def add_cargo_socket():
    """Marks the floor of the cargo bed: the level with the most upward-facing area behind the middle."""
    levels = {}
    for o in meshes():
        for p in o.data.polygons:
            if p.normal.z > 0.9 and p.center.y < 0:
                area, along = levels.get(round(p.center.z, 1), (0, 0))
                levels[round(p.center.z, 1)] = (area + p.area, along + p.center.y * p.area)
    if not levels:
        return
    height, (area, along) = max(levels.items(), key=lambda level: level[1][0])
    socket = bpy.data.objects.new("cargo_0", None)
    socket.location = (0, along / area, height)
    bpy.context.scene.collection.objects.link(socket)
    print(f"cargo bed floor at {height:.1f} m")


def triangles(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def is_team_material(obj, polygon):
    slots = obj.material_slots
    material = slots[polygon.material_index].material if polygon.material_index < len(slots) else None
    return material is not None and material.name.lower().startswith("team")


def team_faces(objects, asset):
    """Faces that take the team color: the ones given a "team" material, or else the highest upward-facing ones."""
    chosen = {(o.name, p.index) for o in objects for p in o.data.polygons if is_team_material(o, p)}
    if chosen:
        return chosen, "painted by hand"
    total = sum(p.area for o in objects for p in o.data.polygons)
    height = bounds(objects)[1].z
    share = 0.045 if asset["kind"] == "unit" else 0.03
    # A part's vertices are relative to its pivot, so add the pivot's height back.
    faces = ((o.location.z + p.center.z, p, o.name) for o in objects if part_of(o) != "barrel" for p in o.data.polygons)
    lowest = height * 0.45
    # On a truck only the cab is painted; the bed and its rails stay plain under the cargo.
    bed = bpy.context.scene.objects.get("cargo_0")
    if bed:
        lowest = max(lowest, bed.matrix_world.translation.z + 1.0)
    up = [(z, p.area, name, p.index) for z, p, name in faces if p.normal.z > 0.75 and z > lowest]
    area = 0
    for _, face_area, name, index in sorted(up, reverse=True):
        if area >= total * share:
            break
        if area + face_area <= total * share * 1.4:
            chosen.add((name, index))
            area += face_area
    return chosen, f"automatic, {area / total:.0%} of the surface"


def paint_mask(objects, faces):
    for o in objects:
        mesh = o.data
        while mesh.color_attributes:
            mesh.color_attributes.remove(mesh.color_attributes[0])
        colors = mesh.color_attributes.new("Color", "BYTE_COLOR", "CORNER")
        for polygon in mesh.polygons:
            alpha = 1.0 if (o.name, polygon.index) in faces else 0.0
            for loop in polygon.loop_indices:
                colors.data[loop].color = (1, 1, 1, alpha)
        mesh.color_attributes.active_color_index = 0
        mesh.color_attributes.render_color_index = 0


def main_material(objects):
    """The material that carries the base color texture. Everything is moved onto it."""
    candidates = [s.material for o in objects for s in o.material_slots if s.material and not s.material.name.lower().startswith("team")]
    material = next((m for m in candidates if base_image(m)), candidates[0] if candidates else None)
    if material is None:
        sys.exit("The model has no material")
    for o in objects:
        o.data.materials.clear()
        o.data.materials.append(material)
        for polygon in o.data.polygons:
            polygon.material_index = 0
    return material


def base_image(material):
    if not material.use_nodes:
        return None
    for node in material.node_tree.nodes:
        if node.type == "BSDF_PRINCIPLED":
            queue = [link.from_node for link in node.inputs["Base Color"].links]
            while queue:
                source = queue.pop(0)
                if source.type == "TEX_IMAGE" and source.image:
                    return source.image
                queue += [link.from_node for i in source.inputs for link in i.links]
    return None


def mean_luminance(objects, image):
    """Average linear brightness of the surfaces the camera sees (those facing up or sideways, weighted toward up),
    so the shader can normalize it. Dark undersides and insides would otherwise hide how pale a roof is."""
    if image is None:
        return 0.2
    width, height = image.size
    pixels = np.empty(width * height * 4, dtype=np.float32)
    image.pixels.foreach_get(pixels)
    rgb = pixels.reshape(height, width, 4)[..., :3]
    total = weight = 0.0
    for o in objects:
        uv = o.data.uv_layers.active
        if uv is None:
            continue
        for p in o.data.polygons:
            if p.normal.z < 0.5:
                continue
            corners = [Vector(uv.data[i].uv) for i in p.loop_indices]
            center = sum(corners, Vector((0, 0))) / len(corners)
            # The centroid and points halfway to each corner, so one dark seam doesn't decide a large face.
            samples = [center] + [(center + c) / 2 for c in corners]
            values = np.array([rgb[int(s.y % 1 * (height - 1)), int(s.x % 1 * (width - 1))] for s in samples])
            linear = np.where(values <= 0.04045, values / 12.92, ((values + 0.055) / 1.055) ** 2.4)
            total += float((linear @ (0.2126, 0.7152, 0.0722)).mean()) * p.area
            weight += p.area
    return max(total / weight, 0.02) if weight else 0.2


def set_origin(obj, point):
    obj.data.transform(Matrix.Translation(-point))
    obj.location = point


def set_pivots():
    """Turrets turn about the middle of their base, barrels about their rear end. Empties named pivot_<part> override."""
    for name in PARTS:
        found = [o for o in meshes() if part_of(o) == name]
        if not found:
            continue
        obj = found[0]
        if len(found) > 1:
            activate(obj, found[1:])
            bpy.ops.object.join()
        obj.name = name
        low, high = bounds([obj])
        marker = bpy.context.scene.objects.get("pivot_" + name)
        if marker:
            point = marker.matrix_world.translation.copy()
        elif name == "turret":
            point = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
        else:
            point = Vector(((low.x + high.x) / 2, low.y, (low.z + high.z) / 2))
        set_origin(obj, point)


def reparent(child, parent):
    world = child.matrix_world.copy()
    child.parent = parent
    child.matrix_world = world


def export(asset, work, out):
    out.mkdir(parents=True, exist_ok=True)
    info = {}
    full = None
    for lod, ratio in enumerate(LODS):
        bpy.ops.wm.open_mainfile(filepath=str(work))
        bpy.context.view_layer.update()
        objects = meshes()
        if not any(part_of(o) == "hull" for o in objects):
            sys.exit("The work file needs a hull: an object not named turret or barrel")
        sockets = [o for o in bpy.context.scene.objects if o.name.startswith(SOCKETS)]
        parents = {s.name: part_of(s.parent) if s.parent else "hull" for s in sockets}
        for o in sockets:
            reparent(o, None)
        bpy.context.view_layer.update()
        bake_transforms(objects)

        rest = [o for o in meshes() if part_of(o) == "hull"]
        if len(rest) > 1:
            activate(rest[0], rest[1:])
            bpy.ops.object.join()
        rest[0].name = "hull"
        set_pivots()
        bpy.context.view_layer.update()
        objects = meshes()

        faces, how = team_faces(objects, asset)
        paint_mask(objects, faces)
        material = main_material(objects)
        image = base_image(material)
        if lod == 0:
            info["meanLuminance"] = round(mean_luminance(objects, image), 4)
            info["parts"] = sorted(o.name for o in objects)
            full = sum(triangles(o) for o in objects)
            print(f"team mask: {how}")
        for i in bpy.data.images:
            if max(i.size) > asset["texture"]:
                i.scale(asset["texture"], asset["texture"])
                i.pack()

        keep = min(1.0, asset["triangles"] * ratio / full)
        if keep < 1:
            for o in objects:
                modifier = o.modifiers.new("lod", "DECIMATE")
                modifier.ratio = keep
                modifier.use_collapse_triangulate = True

        by_name = {o.name: o for o in objects}
        if "turret" in by_name:
            reparent(by_name["turret"], by_name["hull"])
        if "barrel" in by_name:
            reparent(by_name["barrel"], by_name.get("turret", by_name["hull"]))
        for s in sockets:
            reparent(s, by_name.get(parents[s.name], by_name["hull"]))
        for marker in [o for o in bpy.context.scene.objects if o.name.startswith("pivot_")]:
            bpy.data.objects.remove(marker)

        target = out / f"{asset['id']}_lod{lod}.glb"
        bpy.ops.export_scene.gltf(
            filepath=str(target), export_format="GLB", export_yup=True, export_apply=True,
            export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_active_vertex_color_when_no_material=True,
            # Lower detail levels share the textures of the full model.
            export_image_format="AUTO" if lod == 0 else "NONE")
        evaluated = bpy.context.evaluated_depsgraph_get()
        count = 0
        for o in objects:
            mesh = o.evaluated_get(evaluated).to_mesh()
            count += sum(len(p.vertices) - 2 for p in mesh.polygons)
        print(f"wrote {target.name}: {count} triangles")
        info[f"trianglesLod{lod}"] = count
    (out / f"{asset['id']}.json").write_text(json.dumps(info, indent=2) + "\n", encoding="utf-8")


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    names = [a for a in args if not a.startswith("--")]
    options = dict(a[2:].split("=", 1) if "=" in a else (a[2:], "") for a in args if a.startswith("--"))
    manifest = load_json(Path(__file__).parent / "manifest.json")
    asset = next((a for a in manifest["assets"] if names and a["id"] == names[0]), None)
    if asset is None:
        sys.exit("Name one of: " + ", ".join(a["id"] for a in manifest["assets"]))

    raw = Path(options.get("raw") or ROOT / "art" / "raw" / asset["id"] / "model.glb").resolve()
    work = Path(options.get("work") or ROOT / "art" / "work" / f"{asset['id']}.blend").resolve()
    out = Path(options.get("out") or ROOT / "game" / "assets" / "models").resolve()
    if "redo" in options or not work.exists():
        if not raw.exists():
            sys.exit(f"{raw} does not exist")
        prepare(asset, raw, work, float(options.get("yaw") or asset["yaw"]))
    else:
        print(f"using the existing {work} (--redo starts over from the raw model)")
    export(asset, work, out)


main()
