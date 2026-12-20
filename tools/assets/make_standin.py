"""Makes a rough textured model to test the pipeline without spending anything. Runs inside Blender:

    blender --background --factory-startup --python tools/assets/make_standin.py -- OUT.glb [tank|block] [--parts]

It is deliberately unlike the game's scale and ground level, so that the cleanup step has work to do.
--parts keeps turret and barrel as separate objects, as they are after the manual step.
"""
import sys

import bpy
import numpy as np

args = sys.argv[sys.argv.index("--") + 1:]
out, shape = args[0], args[1] if len(args) > 1 and not args[1].startswith("--") else "tank"
bpy.ops.wm.read_factory_settings(use_empty=True)

# A texture with olive paint on the left and dark trim on the right.
SIZE = 2048
pixels = np.ones((SIZE, SIZE, 4), dtype=np.float32)
noise = np.random.default_rng(1).uniform(0.85, 1.15, (SIZE // 32, SIZE // 32)).repeat(32, 0).repeat(32, 1)[..., None]
pixels[:, : SIZE // 2, :3] = np.array((0.42, 0.43, 0.35)) * noise[:, : SIZE // 2]
pixels[:, SIZE // 2 :, :3] = np.array((0.18, 0.19, 0.2)) * noise[:, SIZE // 2 :]
image = bpy.data.images.new("base", SIZE, SIZE)
image.pixels.foreach_set(np.clip(pixels, 0, 1).astype(np.float32).ravel())
image.pack()
material = bpy.data.materials.new("generated")
material.use_nodes = True
texture = material.node_tree.nodes.new("ShaderNodeTexImage")
texture.image = image
material.node_tree.links.new(texture.outputs["Color"], material.node_tree.nodes["Principled BSDF"].inputs["Base Color"])


def box(name, x, y, z, w, d, h, dark=False):
    """Front is +Y. z is the underside."""
    bpy.ops.mesh.primitive_cube_add(location=(x, y, z + h / 2))
    obj = bpy.context.object
    obj.name = name
    obj.scale = (w / 2, d / 2, h / 2)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.subdivide(number_cuts=40)
    bpy.ops.object.mode_set(mode="OBJECT")
    uv = obj.data.uv_layers.active
    for loop in uv.data:
        loop.uv = (loop.uv.x * 0.45 + (0.52 if dark else 0.02), loop.uv.y * 0.9 + 0.05)
    obj.data.materials.append(material)
    return obj


if shape == "tank":
    box("track_l", -0.38, 0, -0.5, 0.24, 1.64, 0.26, True)
    box("track_r", 0.38, 0, -0.5, 0.24, 1.64, 0.26, True)
    box("body", 0, 0, -0.4, 0.96, 1.56, 0.24)
    box("turret" if "--parts" in args else "top", 0, -0.1, -0.16, 0.66, 0.84, 0.22)
    box("barrel" if "--parts" in args else "gun", 0, 0.78, -0.08, 0.08, 0.92, 0.08, True)
else:
    box("pad", 0, 0, -0.5, 2.0, 1.5, 0.08, True)
    box("hall", -0.45, 0, -0.42, 0.9, 1.1, 0.45)
    box("tank_a", 0.45, -0.35, -0.42, 0.5, 0.5, 0.55)
    box("tank_b", 0.45, 0.35, -0.42, 0.5, 0.5, 0.55)
    box("stack", 0.8, 0.6, -0.42, 0.1, 0.1, 1.1, True)

bpy.ops.export_scene.gltf(filepath=out, export_format="GLB")
print("wrote", out)
