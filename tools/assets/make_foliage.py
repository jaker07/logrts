"""Builds the foliage atlas and copies the bark and gravel textures into the game.

    python -I tools/assets/make_foliage.py <folder of unpacked downloads>

The folder holds the CC0 sets listed in game/assets/textures/SOURCES.md: LeafSet009, LeafSet010, LeafSet030 and
Foliage001 from ambientCG (each in its own folder), Bark012, Gravel023, and fir_twig_diff/alpha.jpg from Poly Haven.
Needs numpy and Pillow.
"""
import colorsys
import os
import random
import sys

import numpy as np
from PIL import Image

TILE = 512
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "game", "assets", "textures")


def cutouts(color_path, alpha_path, smallest, keep=lambda x, y: True):
    """The separate shapes on a sheet, each as its own RGBA picture, largest first."""
    color = Image.open(color_path).convert("RGB")
    alpha = Image.open(alpha_path).convert("L").resize(color.size)
    grid = 384
    mask = np.array(alpha.resize((grid, grid), Image.BILINEAR)) > 60
    seen = np.zeros_like(mask)
    found = []
    for sy, sx in zip(*np.nonzero(mask)):
        if seen[sy, sx]:
            continue
        seen[sy, sx] = True
        stack, cells = [(sy, sx)], []
        while stack:
            y, x = stack.pop()
            cells.append((y, x))
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    ny, nx = y + dy, x + dx
                    if 0 <= ny < grid and 0 <= nx < grid and mask[ny, nx] and not seen[ny, nx]:
                        seen[ny, nx] = True
                        stack.append((ny, nx))
        ys, xs = [c[0] for c in cells], [c[1] for c in cells]
        if len(cells) < smallest or not keep(sum(xs) / len(xs) / grid, sum(ys) / len(ys) / grid):
            continue
        own = np.zeros((grid, grid), np.uint8)
        for y, x in cells:
            own[max(y - 1, 0):y + 2, max(x - 1, 0):x + 2] = 255
        sx_, sy_ = color.width / grid, color.height / grid
        box = (int((min(xs) - 1) * sx_), int((min(ys) - 1) * sy_), int((max(xs) + 2) * sx_), int((max(ys) + 2) * sy_))
        box = (max(box[0], 0), max(box[1], 0), min(box[2], color.width), min(box[3], color.height))
        part = np.minimum(np.array(alpha.crop(box)), np.array(Image.fromarray(own).resize(color.size).crop(box)))
        cut = color.crop(box).convert("RGBA")
        cut.putalpha(Image.fromarray(part))
        found.append((len(cells), cut))
    return [cut for _, cut in sorted(found, key=lambda f: -f[0])]


def tone(cut, hue, saturation, value):
    """Recolors a leaf to a muted natural color, keeping its veins and shading."""
    pixels = np.array(cut).astype(np.float32)
    light = pixels[..., :3] @ np.array([0.299, 0.587, 0.114], np.float32)
    solid = pixels[..., 3] > 128
    mean = light[solid].mean() if solid.any() else 128
    detail = np.clip(1 + (light / max(mean, 1) - 1) * 0.8, 0.5, 1.6)
    base = np.array(colorsys.hsv_to_rgb(hue, saturation, value), np.float32) * 255
    pixels[..., :3] = np.clip(detail[..., None] * base, 0, 255)
    return Image.fromarray(pixels.astype(np.uint8))


def stamp(tile, cut, length, angle, anchor):
    """Pastes a shape scaled to a length, turned, with its middle at a point."""
    scale = length / max(cut.size)
    piece = cut.resize((max(int(cut.width * scale), 2), max(int(cut.height * scale), 2)), Image.LANCZOS)
    piece = piece.rotate(angle, Image.BICUBIC, expand=True)
    x, y = int(anchor[0] - piece.width / 2), int(anchor[1] - piece.height / 2)
    tile.alpha_composite(piece, (max(x, 0), max(y, 0)), (max(-x, 0), max(-y, 0)))


def clump(shapes, rng, count, length, hue, saturation, values):
    """A rough round mass of leaves with a ragged edge: darker ones behind, lighter in front."""
    tile = Image.new("RGBA", (TILE, TILE))
    half = TILE / 2
    reach = half - length * 0.75
    for i in range(count):
        t = i / count
        a, r = rng.uniform(0, 2 * np.pi), reach * rng.random() ** 0.55
        value = values[0] + (values[1] - values[0]) * t + rng.uniform(-0.04, 0.04)
        leaf = tone(rng.choice(shapes), hue + rng.uniform(-0.02, 0.02), saturation + rng.uniform(-0.06, 0.06), value)
        stamp(tile, leaf, length * rng.uniform(0.75, 1.2), rng.uniform(0, 360), (half + r * np.cos(a), half + r * np.sin(a)))
    return tile


def tuft(blades, rng):
    """Grass blades fanning out from the middle of the bottom edge."""
    tile = Image.new("RGBA", (TILE, TILE))
    for i in range(70):
        lean = rng.gauss(0, 20)
        length = rng.uniform(0.45, 0.9) * TILE * (1 - abs(lean) / 130)
        blade = tone(rng.choice(blades), rng.uniform(0.17, 0.23), 0.45, 0.34 + 0.24 * i / 70)
        scale = length / blade.height
        blade = blade.resize((max(int(blade.width * scale * 1.6), 3), int(length)), Image.LANCZOS)
        # Turn about the foot of the blade.
        pad = Image.new("RGBA", (int(length * 2), int(length * 2)))
        pad.alpha_composite(blade, (int(length - blade.width / 2), 0))
        pad = pad.rotate(lean, Image.BICUBIC, center=(length, length))
        x, y = int(TILE / 2 + rng.uniform(-90, 90) - length), int(TILE - 4 - length)
        tile.alpha_composite(pad, (max(x, 0), max(y, 0)), (max(-x, 0), max(-y, 0)))
    return tile


def bleed(tile):
    """Gives the see-through pixels the leaves' color, so that smaller mipmaps don't grow dark fringes."""
    pixels = np.array(tile)
    solid = pixels[..., 3] > 128
    pixels[~(pixels[..., 3] > 8), :3] = pixels[solid][:, :3].mean(axis=0).astype(np.uint8)
    return Image.fromarray(pixels)


def main(source):
    rng = random.Random(7)
    def leaf_set(name, smallest):
        folder = os.path.join(source, name)
        return cutouts(os.path.join(folder, f"{name}_1K-JPG_Color.jpg"), os.path.join(folder, f"{name}_1K-JPG_Opacity.jpg"), smallest)

    maple, lime, oak = leaf_set("LeafSet010", 500), leaf_set("LeafSet009", 500), leaf_set("LeafSet030", 150)
    blades = leaf_set("Foliage001", 100)
    twigs = cutouts(os.path.join(source, "fir_twig_diff.jpg"), os.path.join(source, "fir_twig_alpha.jpg"), 250,
                    lambda x, y: x > 0.1 and y < 0.8)[:6]
    print("shapes:", len(maple), len(lime), len(oak), len(blades), len(twigs))
    tiles = [
        clump(maple, rng, 150, 92, 0.22, 0.52, (0.24, 0.48)),
        clump(lime, rng, 190, 80, 0.20, 0.48, (0.26, 0.54)),
        clump(oak, rng, 200, 90, 0.24, 0.45, (0.20, 0.42)),
        clump(twigs, rng, 75, 190, 0.30, 0.38, (0.18, 0.36)),
        tuft(blades, rng),
        clump(lime, rng, 120, 66, 0.19, 0.40, (0.24, 0.46)),
    ]
    atlas = Image.new("RGBA", (TILE * 3, TILE * 2))
    for i, tile in enumerate(tiles):
        atlas.paste(bleed(tile), (i % 3 * TILE, i // 3 * TILE))
    atlas.save(os.path.join(OUT, "foliage.png"), optimize=True)

    def copy(path, name):
        Image.open(os.path.join(source, path)).convert("RGB").save(os.path.join(OUT, name), quality=90)

    copy("Bark012/Bark012_1K-JPG_Color.jpg", "bark_color.jpg")
    copy("Bark012/Bark012_1K-JPG_NormalGL.jpg", "bark_normal.jpg")
    copy("Gravel023/Gravel023_1K-JPG_Color.jpg", "gravel_color.jpg")


if __name__ == "__main__":
    main(sys.argv[1])
