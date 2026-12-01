"""Renders Short Drive's icon: the game's car on a desert road, built from Assets/Car/Models/build_car.py.

    blender -b --factory-startup -P Tools/make_icon.py

Writes into Assets/Icon:
    IconBackground.png, IconForeground.png   the two layers of Android's adaptive icon (the car and its shadow in front)
    Icon.png                                 both together, cropped to what a launcher shows, for everything else

An adaptive icon layer is 108 units wide, the launcher shows the middle 72, and only the middle circle 66 across is
sure to be seen, so the car stays inside that.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "Icon")
sys.path.insert(0, os.path.join(ROOT, "Assets", "Car", "Models"))
sys.dont_write_bytecode = True
import build_car  # noqa: E402

LAYER = 1296            # 3 x the largest size Android asks for
ICON = LAYER * 2 // 3   # the middle 72 of 108

CAMERA_HEIGHT = 2.5
HORIZON = 0.635         # up the layer, 0 to 1
LENS = 80.0
CAMERA_DISTANCE = 17.2
CAR_HEADING = -33.0     # degrees; 0 drives away from the camera, 180 towards it
CAR_SHIFT = 0.17        # metres right, to sit in the middle


def linear(r, g, b):
    """The game's colours are sRGB; Blender wants linear."""
    def channel(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (channel(r), channel(g), channel(b), 1.0)


def material(name, colour, roughness=0.9, metallic=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = linear(*colour)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    return mat


def paint_car():
    """The red of Assets/Car/Materials/CarPaint.mat."""
    bsdf = bpy.data.materials["CarPaint"].node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = linear(0.74, 0.09, 0.05)
    bsdf.inputs["Metallic"].default_value = 0.35
    bsdf.inputs["Roughness"].default_value = 0.22
    # The trunk's blank chrome plate mirrors the sky and reads as a blue screen at this size, so paint it.
    plate = material("NumberPlate", (0.93, 0.90, 0.80), 0.6)
    for slot in bpy.data.objects["Trunk"].material_slots:
        if slot.material.name == "CarChrome":
            slot.material = plate


def mesh(name, vertices, faces, mat):
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces)
    data.materials.append(mat)
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    return obj


def ribbon(name, centre, left, right, z, mat, start=-30.0, end=900.0, step=1.0, dashed=None):
    """A strip following the road's centre line, from `left` to `right` of it."""
    vertices, faces = [], []
    y = start
    while y < end:
        y1 = y + step
        if dashed is None or (y % dashed[1]) < dashed[0]:
            i = len(vertices)
            vertices += [(centre(y) + left, y, z), (centre(y) + right, y, z),
                         (centre(y1) + right, y1, z), (centre(y1) + left, y1, z)]
            faces.append((i, i + 1, i + 2, i + 3))
        y = y1
    return mesh(name, vertices, faces, mat)


def road_centre(y):
    """Straight under the car, which points along the first bend, then winding away."""
    ahead = y + 6.0
    slope = math.tan(math.radians(-CAR_HEADING))
    reach = 22.0
    bend = reach * math.sin(ahead / reach) * math.exp(-ahead / 90.0) if ahead > 0.0 else ahead
    return slope * (bend - 6.0)


def cylinder(name, points, radius, mat):
    """A rounded tube through `points`, for cactus trunks and arms."""
    data = bpy.data.curves.new(name, 'CURVE')
    data.dimensions = '3D'
    data.bevel_depth = radius
    data.bevel_resolution = 5
    data.use_fill_caps = True
    spline = data.splines.new('POLY')
    spline.points.add(len(points) - 1)
    for point, co in zip(spline.points, points):
        point.co = (*co, 1.0)
    data.materials.append(mat)
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    for end in (points[0], points[-1]):
        bpy.ops.mesh.primitive_uv_sphere_add(radius=radius, location=end, segments=24, ring_count=12)
        bpy.context.active_object.data.materials.append(mat)
        bpy.ops.object.shade_smooth()
    return obj


def cactus(x, y, height, mat):
    r = height * 0.075
    cylinder("Trunk", [(x, y, 0), (x, y, height)], r, mat)
    for side, low, out, top in ((-1, 0.40, 0.25, 0.76), (1, 0.52, 0.23, 0.84)):
        cylinder("Arm", [(x, y, height * low), (x + side * height * out * 0.75, y, height * low),
                         (x + side * height * out, y, height * (low + 0.07)),
                         (x + side * height * out, y, height * top)], r * 0.72, mat)


def mesa(x, y, width, height, mat):
    sides = 9
    vertices, faces = [], []
    for z, scale in ((0.0, 1.35), (height * 0.35, 1.05), (height * 0.45, 0.86), (height, 0.76)):
        for k in range(sides):
            a = 2 * math.pi * k / sides
            wobble = 1.0 + 0.10 * math.sin(k * 2.7 + x)
            vertices.append((x + math.cos(a) * width / 2 * scale * wobble,
                             y + math.sin(a) * width / 2 * scale * wobble, z))
    for ring in range(3):
        for k in range(sides):
            a, b = ring * sides + k, ring * sides + (k + 1) % sides
            faces.append((a, b, b + sides, a + sides))
    faces.append(tuple(range(3 * sides, 4 * sides)))
    mesh("Mesa", vertices, faces, mat)


def rock(x, y, size, mat, seed):
    rng = random.Random(seed)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=size, location=(x, y, size * 0.25))
    obj = bpy.context.active_object
    for v in obj.data.vertices:
        v.co *= rng.uniform(0.7, 1.25)
    obj.scale = (1.0, 0.8, 0.65)
    obj.data.materials.append(mat)


def build_scenery():
    sand = material("Sand", (0.87, 0.62, 0.36), 1.0)
    road = material("Road", (0.23, 0.22, 0.23), 0.85)
    yellow = material("Yellow", (0.97, 0.74, 0.12), 0.7)
    white = material("White", (0.92, 0.89, 0.80), 0.7)
    green = material("Cactus", (0.22, 0.45, 0.20), 0.8)
    red_rock = material("MesaRock", (0.72, 0.36, 0.23), 1.0)
    far_rock = material("FarRock", (0.76, 0.50, 0.44), 1.0)
    stone = material("Rock", (0.55, 0.37, 0.27), 1.0)

    mesh("Ground", [(-3000, -200, 0), (3000, -200, 0), (3000, 3000, 0), (-3000, 3000, 0)], [(0, 1, 2, 3)], sand)
    ribbon("Road", road_centre, -3.1, 3.1, 0.01, road)
    for side in (-2.75, 2.6):
        ribbon("Edge", road_centre, side, side + 0.15, 0.02, white)
    ribbon("Centre", road_centre, -0.09, 0.09, 0.02, yellow, start=-30.0, step=0.5, dashed=(3.5, 6.0))

    def place(u, distance):
        """World x, y that appears `u` across the layer (0 to 1), `distance` from the camera."""
        return ((u - 0.5) * distance * 36.0 / LENS, distance - CAMERA_DISTANCE)

    cactus(*place(0.280, 35.0), 4.3, green)
    cactus(*place(0.790, 52.0), 3.4, green)
    mesa(*place(0.22, 420.0), 52.0, 17.0, red_rock)
    mesa(*place(0.11, 520.0), 60.0, 11.0, far_rock)
    mesa(*place(0.80, 380.0), 40.0, 21.0, red_rock)
    mesa(*place(0.68, 640.0), 90.0, 14.0, far_rock)
    for seed, (u, distance, size) in enumerate(((0.17, 27.0, 0.40), (0.88, 17.0, 0.36), (0.30, 52.0, 0.55),
                                                (0.80, 36.0, 0.45), (0.10, 31.0, 0.50))):
        rock(*place(u, distance), size, stone, seed)


def build_sky():
    world = bpy.data.worlds.new("Sky")
    bpy.context.scene.world = world
    world.use_nodes = True
    tree = world.node_tree
    nodes, links = tree.nodes, tree.links
    coords = nodes.new("ShaderNodeTexCoord")
    split = nodes.new("ShaderNodeSeparateXYZ")
    links.new(coords.outputs["Generated"], split.inputs[0])
    ramp = nodes.new("ShaderNodeValToRGB")
    links.new(split.outputs["Z"], ramp.inputs[0])
    stops = ((0.000, (0.99, 0.83, 0.58)), (0.025, (0.97, 0.88, 0.72)), (0.065, (0.62, 0.82, 0.88)),
             (0.130, (0.27, 0.61, 0.84)), (0.600, (0.14, 0.38, 0.70)))
    elements = ramp.color_ramp.elements
    while len(elements) < len(stops):
        elements.new(0.5)
    for element, (position, colour) in zip(elements, stops):
        element.position = position
        element.color = linear(*colour)
    background = nodes["Background"]
    links.new(ramp.outputs["Color"], background.inputs["Color"])
    background.inputs["Strength"].default_value = 0.85

    # The sun is only a picture of one: an unlit disc, far off.
    disc = bpy.data.materials.new("SunDisc")
    disc.use_nodes = True
    output = disc.node_tree.nodes["Material Output"]
    glow = disc.node_tree.nodes.new("ShaderNodeEmission")
    glow.inputs["Color"].default_value = linear(1.0, 0.88, 0.45)
    disc.node_tree.links.new(glow.outputs[0], output.inputs["Surface"])
    distance = 1500.0
    u, v, radius = 0.645, 0.730, 0.052
    x = (u - 0.5) * distance * 36.0 / LENS
    z = CAMERA_HEIGHT + (v - HORIZON) * distance * 36.0 / LENS
    bpy.ops.mesh.primitive_circle_add(vertices=96, radius=radius * distance * 36.0 / LENS, fill_type='NGON',
                                      location=(x, distance - CAMERA_DISTANCE, z), rotation=(math.pi / 2, 0, 0))
    sun = bpy.context.active_object
    sun.name = "SunDisc"
    sun.data.materials.append(disc)
    sun.visible_diffuse = sun.visible_glossy = sun.visible_shadow = False


def add_light():
    data = bpy.data.lights.new("Sun", 'SUN')
    data.energy = 3.3
    data.color = linear(1.0, 0.93, 0.82)[:3]
    data.angle = math.radians(2.0)
    light = bpy.data.objects.new("Sun", data)
    bpy.context.collection.objects.link(light)
    # Over the viewer's left shoulder, so the side of the car facing us is lit and its shadow falls to the right.
    towards_sun = Vector((-0.50, -0.55, 0.68))
    light.rotation_euler = towards_sun.to_track_quat('Z', 'Y').to_euler()


def add_camera():
    data = bpy.data.cameras.new("Cam")
    data.lens = LENS
    data.sensor_width = 36.0
    data.shift_y = 0.5 - HORIZON     # a level camera keeps the cacti upright
    data.clip_end = 5000.0
    camera = bpy.data.objects.new("Cam", data)
    bpy.context.collection.objects.link(camera)
    camera.location = (0.0, -CAMERA_DISTANCE, CAMERA_HEIGHT)
    camera.rotation_euler = (math.pi / 2, 0.0, 0.0)
    bpy.context.scene.camera = camera


def setup_render():
    scene = bpy.context.scene
    bpy.ops.preferences.addon_enable(module='cycles')
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 128
    scene.cycles.use_denoising = False
    scene.cycles.seed = 1
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x = scene.render.resolution_y = LAYER
    scene.render.image_settings.file_format = 'PNG'


def render(path):
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def load_pixels(path):
    image = bpy.data.images.load(path, check_existing=False)
    pixels = list(image.pixels)
    bpy.data.images.remove(image)
    return pixels


def save_composite(background_path, foreground_path, path):
    back, front = load_pixels(background_path), load_pixels(foreground_path)
    margin = (LAYER - ICON) // 2
    out = []
    for row in range(margin, margin + ICON):
        for column in range(margin, margin + ICON):
            i = (row * LAYER + column) * 4
            a = front[i + 3]
            out += [front[i + c] * a + back[i + c] * (1.0 - a) for c in range(3)] + [1.0]
    image = bpy.data.images.new("Icon", ICON, ICON, alpha=True)
    image.pixels = out
    image.filepath_raw = path
    image.file_format = 'PNG'
    image.save()


def main():
    os.makedirs(OUT, exist_ok=True)
    build_car.build_car()
    paint_car()
    scene = bpy.context.scene
    car = [o for o in scene.objects]
    turn = bpy.data.objects.new("CarTurn", None)
    scene.collection.objects.link(turn)
    bpy.context.view_layer.update()
    for obj in car:
        if obj.parent is None:
            obj.parent = turn
    turn.rotation_euler.z = math.radians(CAR_HEADING)
    turn.location.x = CAR_SHIFT

    build_scenery()
    build_sky()
    add_light()
    add_camera()
    setup_render()
    bpy.context.view_layer.update()
    scenery = [o for o in scene.objects if o not in car and o.type in {'MESH', 'CURVE'}]
    background = os.path.join(OUT, "IconBackground.png")
    foreground = os.path.join(OUT, "IconForeground.png")

    # Behind: everything but the car.
    for obj in car:
        obj.hide_render = True
    render(background)

    # In front: the car over nothing, keeping the shadow it casts on the ground.
    for obj in car:
        obj.hide_render = False
    for obj in scenery:
        if obj.name == "Ground":
            obj.is_shadow_catcher = True
        else:
            obj.hide_render = True
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = 'RGBA'
    render(foreground)

    save_composite(background, foreground, os.path.join(OUT, "Icon.png"))
    print(f"Icon written to {OUT}")


if __name__ == "__main__":
    main()
