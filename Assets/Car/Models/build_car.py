"""Builds Short Drive's car, a four-door saloon with an opening hood and trunk, in Blender, and exports
Assets/Car/Models/Car.fbx. Started as a copy of the Real House car.

Run headless:
    blender -b --factory-startup -P Assets/Car/Models/build_car.py
Optional preview renders:
    blender -b --factory-startup -P Assets/Car/Models/build_car.py -- --render /path/to/preview_dir

Conventions (matches Unity ModelImporter with bakeAxisConversion=true):
- 1 unit = 1 metre (METRIC, scale_length = 1.0).
- Blender +Y = car forward  -> Unity +Z (transform.forward)
- Blender +X = car right    -> Unity +X (transform.right)
- Blender -X = car left     -> Unity -X (driver side, LHD)
- Blender +Z = up           -> Unity +Y (ground at Z = 0.0)
- All mesh transforms applied (rotation = 0, scale = 1).
- Separate objects:
    Body                                     (shell, glass, trim, wheel wells, engine bay and trunk tub)
    Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR   (origin at each wheel's axle center)
    Door_FL, Door_FR, Door_RL, Door_RR       (origin at each door's front hinge; the front doors carry the mirrors)
    Hood                                     (origin at its back-edge hinge)
    Trunk                                    (origin at its front-edge hinge)
    Interior
    SteeringWheel                            (origin at the hub; turns about the column, 22 degrees off the car's forward)
  Empties:
    DriverSeat, ExitPoint, CameraInterior
"""
import argparse
import math
import os
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
DEFAULT_FBX = os.path.join(SCRIPT_DIR, "Car.fbx")

# ---------------------------------------------------------------- dimensions (metres)
WHEEL_R = 0.33
WHEEL_W = 0.23
WHEEL_X = 0.78          # track half-width (1.56 m track)
FRONT_Y = 1.34          # front axle Y
REAR_Y = -1.30          # rear axle Y (wheelbase 2.64 m)

# Materials: name -> (base_color_rgba, metallic, roughness, alpha, emission_rgba, emission_strength)
MATERIAL_SPECS = {
    "CarPaint":     ((0.05, 0.20, 0.44, 1.0), 0.78, 0.14, 1.0, None, 0.0),   # metallic deep ocean blue
    "CarGlass":     ((0.05, 0.09, 0.13, 1.0), 0.05, 0.04, 0.28, None, 0.0),  # clear-tinted automotive glass
    "CarTire":      ((0.045, 0.045, 0.05, 1.0), 0.0, 0.84, 1.0, None, 0.0),  # matte rubber
    "CarRim":       ((0.78, 0.80, 0.84, 1.0), 0.92, 0.18, 1.0, None, 0.0),   # brushed alloy
    "CarChrome":    ((0.91, 0.92, 0.94, 1.0), 1.00, 0.07, 1.0, None, 0.0),   # polished chrome
    "CarTrim":      ((0.07, 0.075, 0.08, 1.0), 0.10, 0.50, 1.0, None, 0.0),  # satin dark plastic trim
    "CarInterior":  ((0.13, 0.135, 0.145, 1.0), 0.0, 0.74, 1.0, None, 0.0),  # dark charcoal interior
    "CarLeather":   ((0.18, 0.14, 0.12, 1.0), 0.0, 0.46, 1.0, None, 0.0),    # warm dark saddle/charcoal leather
    "CarHeadlight": ((0.99, 0.98, 0.92, 1.0), 0.0, 0.06, 1.0, (1.0, 0.98, 0.92, 1.0), 3.5),
    "CarTaillight": ((0.74, 0.03, 0.03, 1.0), 0.0, 0.10, 1.0, (0.92, 0.04, 0.03, 1.0), 2.4),
    "CarBrakeDisc": ((0.46, 0.47, 0.49, 1.0), 0.85, 0.36, 1.0, None, 0.0),
}

MATERIALS = {}


# ---------------------------------------------------------------- scene & material helpers

def init_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0
    MATERIALS.clear()
    for name, (rgba, metallic, roughness, alpha, em_rgba, em_strength) in MATERIAL_SPECS.items():
        mat = bpy.data.materials.new(name=name)
        bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
        if bsdf is None:
            mat.use_nodes = True
            bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
            bsdf.inputs["Metallic"].default_value = metallic
            bsdf.inputs["Roughness"].default_value = roughness
            bsdf.inputs["Alpha"].default_value = alpha
            if "Coat Weight" in bsdf.inputs and name == "CarPaint":
                bsdf.inputs["Coat Weight"].default_value = 0.88
                bsdf.inputs["Coat Roughness"].default_value = 0.05
            if em_rgba is not None and "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = em_rgba
                bsdf.inputs["Emission Strength"].default_value = em_strength
        if alpha < 1.0 and hasattr(mat, "blend_method"):
            mat.blend_method = 'BLEND'
        MATERIALS[name] = mat
    return scene


def create_mesh_object(name, bm, mat_names=None, location=(0.0, 0.0, 0.0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = Vector(location)
    if mat_names:
        for mn in mat_names:
            obj.data.materials.append(MATERIALS[mn])
    return obj


def set_smooth_shading(obj):
    mesh = obj.data
    if hasattr(mesh, "polygons"):
        mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    mesh.update()


def apply_modifiers_and_transforms(obj, bevel_width=0.0, bevel_segments=2, subsurf_levels=0,
                                   bevel_angle_deg=35.0, mirror_x=False):
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)

    if mirror_x:
        m = obj.modifiers.new("Mirror", 'MIRROR')
        m.use_axis = (True, False, False)
        m.use_clip = True
        m.merge_threshold = 0.002

    if bevel_width > 0.0:
        b = obj.modifiers.new("Bevel", 'BEVEL')
        b.width = bevel_width
        b.segments = bevel_segments
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(bevel_angle_deg)
        b.harden_normals = False

    if subsurf_levels > 0:
        s = obj.modifiers.new("Subsurf", 'SUBSURF')
        s.levels = subsurf_levels
        s.render_levels = subsurf_levels
        s.subdivision_type = 'CATMULL_CLARK'

    for mod in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.0005)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(obj.data)
    bm.free()

    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    set_smooth_shading(obj)


def join_objects(target, others):
    if not others:
        return target
    bpy.ops.object.select_all(action='DESELECT')
    target.select_set(True)
    for o in others:
        o.select_set(True)
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.join()
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return target


def add_box_uvs(obj):
    mesh = obj.data
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active
    verts = mesh.vertices
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for li in poly.loop_indices:
            co = verts[mesh.loops[li].vertex_index].co
            if az >= ax and az >= ay:
                uv_layer.data[li].uv = (co.x, co.y)
            elif ax >= ay:
                uv_layer.data[li].uv = (co.y, co.z)
            else:
                uv_layer.data[li].uv = (co.x, co.z)


def bm_add_box(bm, x0, x1, y0, y1, z0, z1, mat_idx=0):
    cx, cy, cz = (x0 + x1) * 0.5, (y0 + y1) * 0.5, (z0 + z1) * 0.5
    sx, sy, sz = abs(x1 - x0), abs(y1 - y0), abs(z1 - z0)
    res = bmesh.ops.create_cube(
        bm, size=1.0,
        matrix=Matrix.Translation((cx, cy, cz)) @ Matrix.Diagonal((sx, sy, sz, 1.0))
    )
    for v in res["verts"]:
        for f in v.link_faces:
            f.material_index = mat_idx
    return res["verts"]


def bm_add_cylinder(bm, center, radius, depth, segments=24, axis='Z', mat_idx=0):
    if axis == 'X':
        rot = Matrix.Rotation(math.pi / 2.0, 4, 'Y')
    elif axis == 'Y':
        rot = Matrix.Rotation(math.pi / 2.0, 4, 'X')
    else:
        rot = Matrix.Identity(4)
    mat = Matrix.Translation(center) @ rot
    res = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segments,
        radius1=radius, radius2=radius, depth=depth, matrix=mat
    )
    for v in res["verts"]:
        for f in v.link_faces:
            f.material_index = mat_idx
    return res["verts"]


def bm_loft_grid(bm, grid, mat_idx=0, cap_start=False, cap_end=False):
    vert_rows = [[bm.verts.new(p) for p in row] for row in grid]
    n_rows = len(vert_rows)
    n_cols = len(vert_rows[0])
    for r in range(n_rows - 1):
        for c in range(n_cols - 1):
            v00 = vert_rows[r][c]
            v01 = vert_rows[r][c + 1]
            v11 = vert_rows[r + 1][c + 1]
            v10 = vert_rows[r + 1][c]
            try:
                f = bm.faces.new((v00, v01, v11, v10))
                f.material_index = mat_idx
            except ValueError:
                pass
    if cap_start and n_cols >= 3:
        try:
            f = bm.faces.new(list(reversed(vert_rows[0])))
            f.material_index = mat_idx
        except ValueError:
            pass
    if cap_end and n_cols >= 3:
        try:
            f = bm.faces.new(vert_rows[-1])
            f.material_index = mat_idx
        except ValueError:
            pass
    return vert_rows


def bm_loft_closed_grid(bm, grid, mat_idx=0, cap_start=True, cap_end=True):
    """Lofts a closed ring cross-section (wraps last col back to col 0 with zero duplicate seam verts)."""
    vert_rows = [[bm.verts.new(p) for p in row] for row in grid]
    n_rows = len(vert_rows)
    n_cols = len(vert_rows[0])
    for r in range(n_rows - 1):
        for c in range(n_cols):
            cn = (c + 1) % n_cols
            v00 = vert_rows[r][c]
            v01 = vert_rows[r][cn]
            v11 = vert_rows[r + 1][cn]
            v10 = vert_rows[r + 1][c]
            try:
                f = bm.faces.new((v00, v01, v11, v10))
                f.material_index = mat_idx
            except ValueError:
                pass
    if cap_start and n_cols >= 3:
        try:
            f = bm.faces.new(list(reversed(vert_rows[0])))
            f.material_index = mat_idx
        except ValueError:
            pass
    if cap_end and n_cols >= 3:
        try:
            f = bm.faces.new(vert_rows[-1])
            f.material_index = mat_idx
        except ValueError:
            pass
    return vert_rows


# ---------------------------------------------------------------- surfaces
#
# The whole shell is a handful of surfaces defined as functions. Panels, pillars, doors, the hood and the trunk lid
# are pieces cut from those same functions, so neighbouring pieces always meet exactly: nothing can float.

ARCH_R = 0.398          # circular painted fender arch radius (~6.8 cm clearance over 0.33 m tire)
ARCH_CENTER_Z = 0.335   # slightly above axle for even visual clearance at resting suspension
ARCH_FILLET_OUT = 0.044 # smooth tangent transition distance beyond ARCH_R into rocker/bumper base

Y_NOSE, Y_TAIL = 2.20, -2.20
GAP = 0.004             # shut line either side of an opening panel
SKIN = 0.025            # body panel thickness

SILL_TOP = 0.300        # bottom of the doors
FRONT_DOOR_Y1 = 0.620   # front edge of the front door
FRONT_DOOR_Y0 = -0.360  # shut line between front and rear doors
B_PILLAR = (-0.395, -0.325)
A_WIDTH = 0.100         # A-pillar, measured along Y
RAIL_T = 0.900          # the roof rail starts this far up the side windows

HOOD_Y0, HOOD_Y1, HOOD_U = 0.860, 2.060, 0.800
TRUNK_Y0, TRUNK_U, TRUNK_V = -1.800, 0.680, 0.640


def curve(table, x):
    """Smooth monotone cubic through (x, y) points, so nothing overshoots between them."""
    n = len(table)
    if x <= table[0][0]:
        return table[0][1]
    if x >= table[-1][0]:
        return table[-1][1]
    slopes = [(table[i + 1][1] - table[i][1]) / (table[i + 1][0] - table[i][0]) for i in range(n - 1)]

    def tangent(i):
        if i == 0:
            return slopes[0]
        if i == n - 1:
            return slopes[-1]
        a, b = slopes[i - 1], slopes[i]
        return 0.0 if a * b <= 0.0 else 2.0 * a * b / (a + b)

    i = next(k for k in range(n - 1) if x <= table[k + 1][0])
    (x0, y0), (x1, y1) = table[i], table[i + 1]
    h = x1 - x0
    t = (x - x0) / h
    t2, t3 = t * t, t * t * t
    return ((2 * t3 - 3 * t2 + 1) * y0 + (t3 - 2 * t2 + t) * h * tangent(i)
            + (-2 * t3 + 3 * t2) * y1 + (t3 - t2) * h * tangent(i + 1))


def lerp(a, b, t):
    return a + (b - a) * t


def lin(a, b, n):
    return [lerp(a, b, i / (n - 1)) for i in range(n)]


# ---- lower body: sides

def belt_z(y):
    """Height of the shoulder line: the foot of every window and the edge of the hood and trunk."""
    return curve([(-2.20, 0.880), (-2.05, 0.938), (-1.66, 0.962), (-0.80, 0.940), (0.00, 0.925), (0.70, 0.915),
                  (1.10, 0.878), (1.55, 0.822), (1.95, 0.748), (2.20, 0.665)], y)


def half_width(y):
    w = curve([(-2.20, 0.745), (-2.05, 0.815), (-1.75, 0.862), (-0.90, 0.878), (0.00, 0.884), (0.80, 0.878),
               (1.70, 0.862), (2.00, 0.815), (2.20, 0.725)], y)
    # Broad, gentle flares over the wheels.
    w += 0.022 * math.exp(-((y - FRONT_Y) / 0.40) ** 2) + 0.024 * math.exp(-((y - REAR_Y) / 0.40) ** 2)
    return w


def base_z(y):
    return curve([(-2.20, 0.350), (-1.90, 0.250), (-1.00, 0.210), (0.80, 0.210), (1.90, 0.225), (2.20, 0.290)], y)


def bottom_z(y):
    """The lower edge of the body, rising over the wheel arches."""
    return side_arch_z(y, FRONT_Y if y > 0.0 else REAR_Y, base_z=base_z(y))


def side_x(y, z):
    """Half width of the body side at any height: one continuous barrel from rocker to shoulder."""
    z0, z1 = base_z(y), belt_z(y)
    h = max(0.0, min(1.0, (z - z0) / (z1 - z0)))
    inset = curve([(0.0, 0.038), (0.15, 0.012), (0.45, 0.000), (0.72, 0.010), (0.90, 0.034), (1.0, 0.070)], h)
    return half_width(y) - inset


def belt_x(y):
    return side_x(y, belt_z(y))


def warp(p):
    """Rounds the nose and tail in plan view. Applied to every point of the outer surfaces."""
    q = p.copy()
    across = min(1.15, abs(p.x) / 0.80) ** 3
    if p.y > 1.75:
        k = min(1.0, (p.y - 1.75) / (Y_NOSE - 1.75))
        q.y -= 0.13 * k * k * across
    elif p.y < -1.80:
        k = min(1.0, (-1.80 - p.y) / (-1.80 - Y_TAIL))
        q.y += 0.09 * k * k * across
    return q


def side_point(sx, y, z):
    return warp(Vector((sx * side_x(y, z), y, z)))


def rear_door_edge(z):
    """Rear edge of the rear door: upright under the window, then curving round the wheel arch."""
    return curve([(0.300, -0.830), (0.350, -0.831), (0.450, -0.846), (0.550, -0.890), (0.650, -0.962),
                  (0.740, -1.048), (0.830, -1.130), (0.945, -1.200), (1.000, -1.232)], z)


def rear_door_edge_z(y):
    """The same edge the other way round: its height at a given Y."""
    low, high = SILL_TOP, 1.000
    for _ in range(40):
        middle = (low + high) / 2
        if rear_door_edge(middle) > y:
            low = middle
        else:
            high = middle
    return (low + high) / 2


# ---- lower body: top (hood, scuttle, rear deck) and the two end faces

def crown(y):
    """How far the middle of the hood or deck stands above its edges."""
    return curve([(-2.20, 0.020), (-1.80, 0.036), (-1.00, 0.040), (0.80, 0.042), (1.60, 0.040), (2.20, 0.022)], y)


def top_point(u, y):
    """u runs from -1 (left edge) to 1 (right edge)."""
    return warp(Vector((u * belt_x(y), y, belt_z(y) + crown(y) * (1.0 - u * u))))


def cap_point(end, u, v):
    """The nose (end = 1) or tail (end = -1): v runs from the bottom edge up to the top surface."""
    y_end = Y_NOSE if end > 0 else Y_TAIL
    z0, z1 = bottom_z(y_end), belt_z(y_end)
    z = lerp(z0, z1, v)
    x = u * side_x(y_end, z)
    y = y_end + end * 0.045 * math.sin(math.pi * v) * (1.0 - u * u)
    return warp(Vector((x, y, z + crown(y_end) * (1.0 - u * u) * v ** 4)))


# ---- greenhouse: side windows and pillars, windshield, rear window, roof

def rail_z(y):
    return 1.385 - 0.050 * ((y + 0.45) / 0.75) ** 2


def rail_x(y):
    return 0.628 - 0.040 * ((y + 0.45) / 0.75) ** 2


def front_edge_y(t):
    """Outer edge of the A-pillar, from the shoulder (t = 0) to the roof (t = 1)."""
    return lerp(0.720, 0.100, t) + 0.022 * math.sin(math.pi * t)


def rear_edge_y(t):
    """Outer edge of the C-pillar."""
    return lerp(-1.660, -1.040, t) - 0.028 * math.sin(math.pi * t)


def rear_window_edge_y(t):
    """Rear edge of the rear door's window frame; the C-pillar lies behind it."""
    return lerp(-1.200, -0.970, t)


def glass_side(sx, y, t):
    z0, z1 = belt_z(y), rail_z(y)
    x = lerp(belt_x(y), rail_x(y), t) + 0.016 * 4.0 * t * (1.0 - t)
    return Vector((sx * x, y, lerp(z0, z1, t)))


ROOF_CROWN = 0.034


def end_window(front, u, t):
    """The windshield or rear window: u from -1 to 1 across, t from the shoulder up to the roof."""
    edge_y = front_edge_y if front else rear_edge_y
    bow = 0.075 if front else -0.050
    top_bow = 0.040 if front else -0.035
    m = 1.0 - u * u
    side = glass_side(1.0, edge_y(t), t)
    edge = Vector((u * side.x, side.y, side.z))
    # The foot lies exactly on the hood or deck surface, the head exactly on the roof.
    y0 = edge_y(0.0)
    foot_y = y0 + bow * m
    foot = Vector((u * belt_x(y0), foot_y, belt_z(foot_y) + crown(foot_y) * m))
    foot_offset = foot - Vector((u * belt_x(y0), y0, belt_z(y0)))
    head_offset = Vector((0.0, top_bow * m, ROOF_CROWN * m))
    return edge + foot_offset.lerp(head_offset, t)


def roof_point(u, v):
    """u from -1 to 1 across, v from the rear window (0) to the windshield (1)."""
    m = 1.0 - u * u
    y = lerp(rear_edge_y(1.0), front_edge_y(1.0), v)
    return Vector((u * rail_x(y), y + lerp(-0.035, 0.040, v) * m, rail_z(y) + ROOF_CROWN * m))


def smax(a, b, k=0.06):
    """C-infinity smooth maximum to eliminate creases where body stations lift over wheel arches."""
    return 0.5 * (a + b + math.sqrt((a - b) * (a - b) + k * k))


def arch_station_ys(axle_y, arch_r=ARCH_R, n_arc=21):
    """Returns monotonically increasing Y stations across a wheel arch, smoothly spacing
    the circular lip and lower rocker/bumper fillet so the painted arch stays rounded and clean."""
    # Transition smoothly down to rocker/bumper outside the circular arc
    ys = [
        axle_y - arch_r - ARCH_FILLET_OUT - 0.040,
        axle_y - arch_r - ARCH_FILLET_OUT,
        axle_y - arch_r - 0.022,
        axle_y - arch_r - 0.006,
    ]
    # Arc from 168 deg down to 12 deg (clean circular crown & flanks)
    a0 = math.radians(168.0)
    a1 = math.radians(12.0)
    for i in range(n_arc):
        theta = a0 + (a1 - a0) * (i / (n_arc - 1))
        ys.append(axle_y + arch_r * math.cos(theta))
    ys.extend([
        axle_y + arch_r + 0.006,
        axle_y + arch_r + 0.022,
        axle_y + arch_r + ARCH_FILLET_OUT,
        axle_y + arch_r + ARCH_FILLET_OUT + 0.040,
    ])
    return ys


def side_arch_z(y, axle_y, base_z=0.21, arch_r=ARCH_R, axle_z=ARCH_CENTER_Z):
    """Smooth C1 wheel-arch cutout height profile: circular arc across the upper 156 deg,
    blending via a cubic Hermite fillet smoothly into the horizontal rocker/bumper base_z."""
    dy = abs(y - axle_y)
    theta_cut = math.radians(12.0)
    dy_cut = arch_r * math.cos(theta_cut)
    z_cut = axle_z + arch_r * math.sin(theta_cut)
    dy_end = arch_r + ARCH_FILLET_OUT

    if dy <= dy_cut:
        return max(base_z, axle_z + math.sqrt(max(0.0, arch_r * arch_r - dy * dy)))
    if dy < dy_end:
        u = (dy - dy_cut) / (dy_end - dy_cut)
        # Smooth cubic ease-out from z_cut down to base_z with zero slope at rocker line
        h00 = 2.0 * u * u * u - 3.0 * u * u + 1.0
        h10 = u * u * u - 2.0 * u * u + u
        # Gentle tangent at transition so lip rolls into rocker without a harsh stepped notch
        m0 = -1.65 * (z_cut - base_z)
        val = h00 * z_cut + h10 * m0 + (1.0 - h00) * base_z
        return max(base_z, min(z_cut, val))
    return base_z


# ---------------------------------------------------------------- building pieces from surfaces

def grid_of(fn, us, vs):
    return [[fn(u, v) for u in us] for v in vs]


def inward_normals(grid):
    """Unit normals over a grid of points, all turned to the same side: toward the inside of the car."""
    rows, cols = len(grid), len(grid[0])
    normals, vote = [], 0.0
    for j in range(rows):
        line = []
        for i in range(cols):
            p = grid[j][i]
            du = grid[j][min(i + 1, cols - 1)] - grid[j][max(i - 1, 0)]
            dv = grid[min(j + 1, rows - 1)][i] - grid[max(j - 1, 0)][i]
            n = du.cross(dv)
            inside = Vector((0.0, max(-1.6, min(1.6, p.y)), 0.65)) - p
            if n.length < 1e-10:
                n = inside
            n.normalize()
            vote += n.dot(inside.normalized())
            line.append(n)
        normals.append(line)
    if vote < 0.0:
        normals = [[-n for n in line] for line in normals]
    return normals


def finish(obj, sharp_deg=40.0):
    set_smooth_shading(obj)
    obj.data.set_sharp_from_angle(angle=math.radians(sharp_deg))
    return obj


def shell(name, grid, thickness=SKIN, outer="CarPaint", inner="CarTrim", rim=None, lift=0.0):
    """A closed panel: the surface in `grid`, a second skin `thickness` inside it, and the edges between them.
    `lift` raises the whole panel off the surface (for lights, handles and the like)."""
    normals = inward_normals(grid)
    names = [outer, inner, rim or outer]
    mats = list(dict.fromkeys(names))
    slot = [mats.index(n) for n in names]
    rows, cols = len(grid), len(grid[0])

    bm = bmesh.new()
    out = [[bm.verts.new(grid[j][i] - normals[j][i] * lift) for i in range(cols)] for j in range(rows)]
    ins = [[bm.verts.new(grid[j][i] + normals[j][i] * (thickness - lift)) for i in range(cols)] for j in range(rows)]

    def face(verts, material):
        try:
            bm.faces.new(verts).material_index = material
        except ValueError:
            pass

    for j in range(rows - 1):
        for i in range(cols - 1):
            face((out[j][i], out[j][i + 1], out[j + 1][i + 1], out[j + 1][i]), slot[0])
            face((ins[j][i], ins[j + 1][i], ins[j + 1][i + 1], ins[j][i + 1]), slot[1])
    border = ([(0, i) for i in range(cols)] + [(j, cols - 1) for j in range(1, rows)]
              + [(rows - 1, i) for i in range(cols - 2, -1, -1)] + [(j, 0) for j in range(rows - 2, 0, -1)])
    for k in range(len(border)):
        (a, b), (c, d) = border[k], border[(k + 1) % len(border)]
        face((out[a][b], ins[a][b], ins[c][d], out[c][d]), slot[2])

    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.0002)
    return finish(create_mesh_object(name, bm, mats))


def sheet(name, grid, material="CarGlass"):
    """A single surface with no thickness, for glass (drawn from both sides)."""
    bm = bmesh.new()
    inside = inward_normals(grid)
    rows, cols = len(grid), len(grid[0])
    verts = [[bm.verts.new(p) for p in row] for row in grid]
    for j in range(rows - 1):
        for i in range(cols - 1):
            try:
                f = bm.faces.new((verts[j][i], verts[j][i + 1], verts[j + 1][i + 1], verts[j + 1][i]))
            except ValueError:
                continue
            f.normal_update()
            if f.normal.dot(inside[j][i]) > 0.0:
                f.normal_flip()
    obj = create_mesh_object_keeping_normals(name, bm, [material])
    return finish(obj)


def create_mesh_object_keeping_normals(name, bm, mat_names):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for mn in mat_names:
        obj.data.materials.append(MATERIALS[mn])
    return obj


def rounded_box(name, x0, x1, y0, y1, z0, z1, material, bevel=0.01):
    bm = bmesh.new()
    bm_add_box(bm, min(x0, x1), max(x0, x1), min(y0, y1), max(y0, y1), min(z0, z1), max(z0, z1))
    obj = create_mesh_object(name, bm, [material])
    if bevel > 0.0:
        apply_modifiers_and_transforms(obj, bevel_width=bevel, bevel_segments=2)
    return finish(obj)


def tube(name, points, radius, material, sides=10):
    """A round bar through a list of points. `radius` is one number or one per point."""
    radii = radius if isinstance(radius, (list, tuple)) else [radius] * len(points)
    pts = [Vector(p) for p in points]
    grid = []
    for i, p in enumerate(pts):
        along = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        ref = Vector((0, 0, 1)) if abs(along.z) < 0.9 else Vector((0, 1, 0))
        a = along.cross(ref).normalized()
        b = along.cross(a)
        grid.append([p + (a * math.cos(2 * math.pi * k / sides) + b * math.sin(2 * math.pi * k / sides)) * radii[i]
                     for k in range(sides)])
    bm = bmesh.new()
    bm_loft_closed_grid(bm, grid, cap_start=True, cap_end=True)
    return finish(create_mesh_object(name, bm, [material]))


def assemble(name, parts, hinge=None):
    """Joins parts into one object, with its origin at `hinge` if it opens."""
    first = parts[0]
    first.name = name
    first.data.name = name
    join_objects(first, parts[1:])
    if hinge is not None:
        for v in first.data.vertices:
            v.co -= hinge
        first.data.update()
        first.location = hinge
    add_box_uvs(first)
    return first


# ---------------------------------------------------------------- wheel wells

def build_wheel_drum(axle_y, side_sign, outer_x_fn, base_z_fn):
    """Builds a smooth recessed inner wheel-well liner tucked cleanly behind the rolled painted
    fender lip with ZERO triangle overlap/z-fighting, lower edges following the exact curved
    arch fillet (no protruding triangular flaps or bottom corner holes), and an inner bulkhead
    at |X|=0.44 for >55 mm wheel clearance at 32 deg steering."""
    bm = bmesh.new()
    # Strictly behind the painted arch cutout (ARCH_R + 14 mm) and strictly inside the open fender
    # cavity (r_cav = ARCH_R + 55 mm, x_in = 0.36) so zero faces intersect FrontClip/RearClip.
    r_liner = ARCH_R + 0.014
    x_in = side_sign * 0.44
    n_arc = 36

    pts_yz = []
    # Lower rear fillet: follow side_arch_z curve shifted outward by +14 mm in dy, stopping strictly
    # above base_z + 10 mm so NOTHING hangs below the curved fender/bumper/rocker bottom!
    theta_cut = math.radians(12.0)
    dy_cut = r_liner * math.cos(theta_cut)
    z_cut = ARCH_CENTER_Z + r_liner * math.sin(theta_cut)
    dy_end = ARCH_R + ARCH_FILLET_OUT + 0.008

    # Rear lower fillet (4 smooth steps rising from bottom edge up into 168 deg arc, strictly inside cavity)
    dy_end = ARCH_R + ARCH_FILLET_OUT - 0.012
    y_r_end = axle_y - dy_end
    z_r_base = base_z_fn(y_r_end) + 0.014
    for k in range(4):
        frac = k / 4.0  # 0 at bottom (dy_end), approaching 1 at dy_cut
        dy = dy_end * (1.0 - frac) + dy_cut * frac
        y = axle_y - dy
        z = max(z_r_base, side_arch_z(axle_y - max(0.0, dy - 0.016), axle_y, base_z=z_r_base) + 0.012)
        pts_yz.append((y, z))

    # Smooth circular upper arch from 168 deg down to 12 deg
    a0 = math.radians(168.0)
    a1 = math.radians(12.0)
    for i in range(n_arc + 1):
        ang = a0 + (a1 - a0) * (i / n_arc)
        y = axle_y + r_liner * math.cos(ang)
        z = ARCH_CENTER_Z + r_liner * math.sin(ang)
        pts_yz.append((y, z))

    # Front lower fillet (4 smooth steps descending from 12 deg arc down to bottom edge, strictly inside cavity)
    y_f_end = axle_y + dy_end
    z_f_base = base_z_fn(y_f_end) + 0.014
    for k in range(1, 5):
        frac = k / 4.0  # approaching 1 at dy_end
        dy = dy_cut * (1.0 - frac) + dy_end * frac
        y = axle_y + dy
        z = max(z_f_base, side_arch_z(axle_y + max(0.0, dy - 0.016), axle_y, base_z=z_f_base) + 0.012)
        pts_yz.append((y, z))

    ring_in = []
    ring_out = []
    for y, z in pts_yz:
        # Tucked strictly 34 mm inboard of outer painted skin (clear of the 19 mm rolled painted lip!)
        x_out = side_sign * max(0.55, outer_x_fn(y, z) - 0.034)
        ring_in.append(bm.verts.new(Vector((x_in, y, z))))
        ring_out.append(bm.verts.new(Vector((x_out, y, z))))

    # Arch ceiling / splash liner strip (oriented facing inward toward the tire)
    for i in range(len(pts_yz) - 1):
        try:
            if side_sign > 0:
                bm.faces.new((ring_in[i], ring_out[i], ring_out[i + 1], ring_in[i + 1]))
            else:
                bm.faces.new((ring_in[i + 1], ring_out[i + 1], ring_out[i], ring_in[i]))
        except ValueError:
            pass

    # Closed inner vertical bulkhead backing the full wheel opening (bottom edge stays above sill/bumper)
    z_mid_bot = max(z_r_base, z_f_base) + 0.004
    center_in = bm.verts.new(Vector((x_in, axle_y, z_mid_bot)))
    for i in range(len(pts_yz) - 1):
        try:
            if side_sign > 0:
                bm.faces.new((center_in, ring_in[i + 1], ring_in[i]))
            else:
                bm.faces.new((center_in, ring_in[i], ring_in[i + 1]))
        except ValueError:
            pass

    o = create_mesh_object("WheelDrum", bm, ["CarTrim"])
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    sol = o.modifiers.new("Solidify", 'SOLIDIFY')
    sol.thickness = 0.004
    sol.offset = 1.0
    bpy.ops.object.modifier_apply(modifier=sol.name)
    apply_modifiers_and_transforms(o, bevel_width=0.0, subsurf_levels=0)
    return o


# ---------------------------------------------------------------- body (everything that doesn't move)

def stations(y0, y1, n, axle=None):
    ys = set(lin(y0, y1, n))
    if axle is not None:
        ys.update(y for y in arch_station_ys(axle) if y0 < y < y1)
    return sorted(ys)


SIDE_V = [0.0, 0.02, 0.06, 0.12, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.78, 0.85, 0.9, 0.94, 0.975, 1.0]


def build_lower_body():
    parts = []
    sill_y = rear_door_edge(SILL_TOP)
    for sx in (-1.0, 1.0):
        s = "L" if sx < 0 else "R"
        # Front fender: from the front door to the nose.
        ys = stations(FRONT_DOOR_Y1, Y_NOSE, 50, FRONT_Y)
        parts.append(shell(f"Fender_{s}", grid_of(
            lambda y, v: side_point(sx, y, lerp(bottom_z(y), belt_z(y), v)), ys, SIDE_V)))
        # Rear quarter: from the tail to the rear door, passing under the door's curved edge over the wheel.
        ys = stations(Y_TAIL, sill_y, 70, REAR_Y)
        ys = sorted(set(ys + [rear_door_edge(z) for z in lin(SILL_TOP, 0.945, 24)]))
        parts.append(shell(f"Quarter_{s}", grid_of(lambda y, v: side_point(
            sx, y, lerp(bottom_z(y), min(belt_z(y), rear_door_edge_z(y) - GAP), v)), ys, SIDE_V)))
        # Sill under both doors.
        parts.append(shell(f"Sill_{s}", grid_of(
            lambda y, z: side_point(sx, y, z), lin(sill_y, FRONT_DOOR_Y1, 24),
            [base_z(0.0), 0.225, 0.250, 0.275, SILL_TOP - GAP])))

        # Dark pillars set behind each shut line, so the gaps show no daylight.
        def jamb(name, y_at, z0, z1):
            grid = grid_of(lambda dy, z: Vector((sx * (side_x(y_at(z) + dy, z) - 0.085), y_at(z) + dy, z)),
                           [-0.035, 0.0, 0.035], lin(z0, z1, 14))
            parts.append(shell(name, grid, thickness=0.02, outer="CarTrim"))

        jamb(f"JambA_{s}", lambda z: FRONT_DOOR_Y1, 0.24, 0.905)
        jamb(f"JambB_{s}", lambda z: FRONT_DOOR_Y0, 0.24, 0.915)
        jamb(f"JambC_{s}", rear_door_edge, 0.28, 0.92)
        parts.append(rounded_box(f"SillInner_{s}", sx * 0.70, sx * 0.815, sill_y - 0.02, FRONT_DOOR_Y1 + 0.02,
                                 0.225, 0.285, "CarTrim"))
    return parts


def build_top_and_ends():
    parts = []
    front_foot = lambda u: end_window(True, u, 0.0).y
    rear_foot = lambda u: end_window(False, u, 0.0).y
    across = lin(-HOOD_U, HOOD_U, 25)

    # Front: scuttle under the windshield, fender tops, and the lip ahead of the hood.
    parts.append(shell("Scuttle", grid_of(
        lambda u, a: top_point(u, lerp(front_foot(u), HOOD_Y0, a)), across, lin(0.0, 1.0, 5)), inner="CarTrim"))
    parts.append(shell("NoseLip", grid_of(
        lambda u, y: top_point(u, y), across, lin(HOOD_Y1, Y_NOSE, 7))))
    for side in (-1.0, 1.0):
        us = sorted(side * u for u in lin(HOOD_U, 1.0, 5))
        parts.append(shell("FenderTop", grid_of(
            lambda u, a: top_point(u, lerp(front_foot(u), Y_NOSE, a)), us, lin(0.0, 1.0, 48))))
    parts.append(shell("Nose", grid_of(
        lambda u, v: cap_point(1, u, v), lin(-1.0, -HOOD_U, 5)[:-1] + across + lin(HOOD_U, 1.0, 5)[1:], SIDE_V)))

    # Rear: deck under the rear window, quarter tops, and the tail round the trunk opening.
    middle = lin(-TRUNK_U, TRUNK_U, 23)
    parts.append(shell("RearDeck", grid_of(
        lambda u, a: top_point(u, lerp(rear_foot(u), TRUNK_Y0, a)), middle, lin(0.0, 1.0, 5))))
    parts.append(shell("TailBelow", grid_of(
        lambda u, v: cap_point(-1, u, v), middle, [v for v in SIDE_V if v < TRUNK_V - 0.02] + [TRUNK_V - 0.012])))
    for side in (-1.0, 1.0):
        us = sorted(side * u for u in lin(TRUNK_U, 1.0, 7))
        parts.append(shell("QuarterTop", grid_of(
            lambda u, a: top_point(u, lerp(rear_foot(u), Y_TAIL, a)), us, lin(0.0, 1.0, 28))))
        parts.append(shell("TailSide", grid_of(lambda u, v: cap_point(-1, u, v), us, SIDE_V)))
    return parts


def build_greenhouse():
    """Roof, pillars and the two fixed windows. The door windows belong to the doors."""
    parts = []
    t_low = lin(0.0, RAIL_T, 15)
    for sx in (-1.0, 1.0):
        s = "L" if sx < 0 else "R"

        def strip(name, rear, front, ts, outer, cols=4):
            grid = grid_of(lambda a, t: glass_side(sx, lerp(rear(t), front(t), a), t), lin(0.0, 1.0, cols), ts)
            parts.append(shell(f"{name}_{s}", grid, thickness=0.040, outer=outer, inner="CarInterior", rim="CarTrim"))

        strip("PillarA", lambda t: front_edge_y(t) - A_WIDTH, front_edge_y, t_low, "CarPaint")
        strip("PillarB", lambda t: B_PILLAR[0], lambda t: B_PILLAR[1], t_low, "CarTrim")
        strip("PillarC", rear_edge_y, rear_window_edge_y, t_low, "CarPaint", cols=10)
        strip("RoofRail", rear_edge_y, front_edge_y, lin(RAIL_T, 1.0, 4), "CarPaint", cols=30)

    across = lin(-1.0, 1.0, 25)
    parts.append(shell("Roof", grid_of(roof_point, across, lin(0.0, 1.0, 20)), thickness=0.036,
                       outer="CarPaint", inner="CarInterior"))

    for front, name in ((True, "Windshield"), (False, "RearWindow")):
        # Painted frame across the head and foot of the window, glass between.
        parts.append(shell(f"{name}Head", grid_of(lambda u, t: end_window(front, u, t), across, lin(0.94, 1.0, 3)),
                           thickness=0.030, inner="CarInterior", rim="CarTrim"))
        parts.append(shell(f"{name}Foot", grid_of(lambda u, t: end_window(front, u, t), across, lin(0.0, 0.035, 3)),
                           thickness=0.022, outer="CarTrim", inner="CarTrim"))
        glass = grid_of(lambda u, t: end_window(front, u, t), across, lin(0.025, 0.95, 17))
        normals = inward_normals(glass)
        parts.append(sheet(name, [[p + n * 0.008 for p, n in zip(row, line)] for row, line in zip(glass, normals)]))
    return parts


def build_trim():
    """Grille, lights, plate recesses and exhausts, all lying on the nose and tail surfaces."""
    parts = []

    def decal(name, end, u0, u1, v0, v1, material, lift=0.006, nu=13, nv=5):
        grid = grid_of(lambda u, v: cap_point(end, u, v), lin(u0, u1, nu), lin(v0, v1, nv))
        parts.append(shell(name, grid, thickness=lift + 0.006, outer=material, inner=material, lift=lift))

    decal("Grille", 1, -0.46, 0.46, 0.56, 0.84, "CarTrim", nu=19)
    decal("GrilleBar", 1, -0.43, 0.43, 0.68, 0.72, "CarChrome", lift=0.011, nu=19, nv=3)
    decal("Intake", 1, -0.62, 0.62, 0.08, 0.30, "CarTrim", nu=19)
    decal("FrontPlate", 1, -0.24, 0.24, 0.34, 0.51, "CarChrome", lift=0.009)
    decal("Diffuser", -1, -0.66, 0.66, 0.02, 0.22, "CarTrim", nu=19)
    for sx in (-1.0, 1.0):
        span = lambda a, b: (min(sx * a, sx * b), max(sx * a, sx * b))
        decal("HeadHousing", 1, *span(0.50, 0.93), 0.60, 0.87, "CarTrim")
        decal("Headlight", 1, *span(0.53, 0.90), 0.65, 0.83, "CarHeadlight", lift=0.012)
        decal("TailHousing", -1, *span(0.70, 0.96), 0.60, 0.88, "CarTrim")
        decal("Taillight", -1, *span(0.72, 0.94), 0.64, 0.85, "CarTaillight", lift=0.012)
        tip = cap_point(-1, sx * 0.50, 0.08)
        parts.append(tube("Exhaust", [tip + Vector((0, 0.14, 0)), tip + Vector((0, -0.03, 0))], 0.038, "CarChrome", 16))
    return parts


def build_firewall():
    """The wall between the cabin and the engine bay: from one side skin to the other, and from the floor up into the
    foot of the windshield, so the engine can't be seen from inside."""
    y, joint = 0.765, 0.855
    across = lin(-1.0, 1.0, 33)

    def wall(u, z):
        return Vector((u * (side_x(y, z) - 0.012), y, z))

    def cowl(u, a):
        # The top edge sits just under the surface and a little to the cabin's side of the joint between the windshield's
        # foot and the scuttle, hiding the painted edge there.
        top = end_window(True, u, 0.0) + Vector((-0.012 * u, -0.008, -0.009))
        return wall(u, joint - 0.006).lerp(top, a)

    return [shell("Firewall", grid_of(wall, across, lin(0.25, joint, 7)), thickness=0.024, outer="CarTrim"),
            shell("Cowl", grid_of(cowl, across, lin(0.0, 1.0, 4)), thickness=0.018, outer="CarInterior",
                  inner="CarInterior")]


def build_underside_and_bays():
    """Floor pan, the engine bay under the hood and the tub under the trunk lid."""
    parts = []
    box = lambda name, *a, **k: parts.append(rounded_box(name, *a, **k))
    # Floor pan, narrowing between the wheels.
    box("FloorPan", -0.80, 0.80, -0.84, 0.80, 0.215, 0.243, "CarTrim")
    box("FloorFront", -0.43, 0.43, 0.78, 1.86, 0.235, 0.262, "CarTrim")
    box("FloorNose", -0.62, 0.62, 1.82, 2.07, 0.262, 0.292, "CarTrim")
    box("FloorRear", -0.43, 0.43, -1.78, -0.82, 0.235, 0.262, "CarTrim")
    box("FloorTail", -0.62, 0.62, -2.08, -1.74, 0.34, 0.372, "CarTrim")

    # Engine bay: firewall, radiator support, engine, air box and battery.
    parts += build_firewall()
    box("RadiatorSupport", -0.60, 0.60, 1.93, 1.99, 0.29, 0.64, "CarTrim")
    box("Radiator", -0.40, 0.40, 1.88, 1.93, 0.32, 0.62, "CarBrakeDisc", bevel=0.006)
    box("EngineBlock", -0.25, 0.25, 1.10, 1.62, 0.28, 0.57, "CarBrakeDisc", bevel=0.04)
    box("RockerCover", -0.19, 0.19, 1.14, 1.58, 0.56, 0.67, "CarTrim", bevel=0.045)
    for y in (1.24, 1.36, 1.48):
        box("CoverRib", -0.14, 0.14, y - 0.016, y + 0.016, 0.66, 0.685, "CarChrome", bevel=0.006)
    parts.append(tube("AirBox", [(-0.20, 1.74, 0.60), (0.14, 1.74, 0.60)], 0.085, "CarTrim", 18))
    parts.append(tube("AirDuct", [(0.12, 1.74, 0.60), (0.19, 1.68, 0.63), (0.16, 1.52, 0.65)], 0.04, "CarTrim", 12))
    parts.append(tube("Hose", [(-0.24, 1.90, 0.55), (-0.30, 1.74, 0.50), (-0.22, 1.60, 0.45)], 0.030, "CarTire"))
    box("Battery", 0.22, 0.41, 0.86, 1.04, 0.48, 0.70, "CarTrim", bevel=0.015)
    box("BatteryTray", 0.20, 0.43, 0.84, 1.06, 0.25, 0.49, "CarTrim")
    for x in (0.26, 0.37):
        parts.append(tube("Terminal", [(x, 0.95, 0.69), (x, 0.95, 0.725)], 0.014, "CarChrome"))
    parts.append(tube("Reservoir", [(-0.33, 0.90, 0.58), (-0.33, 0.90, 0.73)], 0.062, "CarRim", 16))
    parts.append(tube("ReservoirStem", [(-0.33, 0.90, 0.25), (-0.33, 0.90, 0.59)], 0.024, "CarTrim"))

    # Trunk tub.
    box("TrunkFloor", -0.52, 0.52, -1.80, -1.66, 0.44, 0.47, "CarInterior")
    box("TrunkFloorRear", -0.66, 0.66, -2.07, -1.77, 0.44, 0.47, "CarInterior")
    box("TrunkFront", -0.70, 0.70, -1.69, -1.64, 0.45, 0.90, "CarInterior")
    box("TrunkBack", -0.62, 0.62, -2.09, -2.05, 0.35, 0.70, "CarInterior")
    for sx in (-1.0, 1.0):
        box("TrunkSide", sx * 0.66, sx * 0.70, -2.04, -1.76, 0.45, 0.84, "CarInterior")
    return parts


def build_body():
    parts = build_lower_body() + build_top_and_ends() + build_greenhouse() + build_trim() + build_underside_and_bays()
    for sx in (-1.0, 1.0):
        for axle in (FRONT_Y, REAR_Y):
            parts.append(build_wheel_drum(axle, sx, outer_x_fn=side_x, base_z_fn=base_z))
    return assemble("Body", parts)


# ---------------------------------------------------------------- doors, hood and trunk lid (origin at hinge)

def superellipse(a, b, n, angle):
    c, s = math.cos(angle), math.sin(angle)
    return a * math.copysign(abs(c) ** (2.0 / n), c), b * math.copysign(abs(s) ** (2.0 / n), s)


def build_mirror(sx):
    """A door mirror in the style of a Volkswagen saloon's: wide, rounded at every corner, taller inboard, with a
    domed painted front, a black underside and a short black arm to the front corner of the window."""
    centre = Vector((sx * 1.008, 0.470, 1.040))
    half_w, half_h = 0.132, 0.080
    sides = 36

    def ring(dy, scale_w, scale_h, shift_x=0.0, shift_z=0.0):
        points = []
        for k in range(sides):
            dx, dz = superellipse(half_w * scale_w, half_h * scale_h, 3.4, 2.0 * math.pi * k / sides)
            outward = dx / half_w
            if dz > 0.0:
                dz -= 0.013 * max(0.0, outward + 0.2) ** 2       # the top falls away outward
            else:
                dz += 0.022 * max(0.0, outward) ** 2             # the bottom sweeps up to meet it
            points.append(centre + Vector((sx * (dx + shift_x), dy, dz + shift_z)))
        return points

    # From the flat rear face forward to the domed front.
    rings = [ring(-0.050, 0.93, 0.90), ring(-0.054, 0.98, 0.96), ring(-0.045, 1.00, 1.00), ring(-0.012, 1.00, 1.00),
             ring(0.016, 0.97, 0.96, -0.002), ring(0.038, 0.90, 0.88, -0.006), ring(0.053, 0.77, 0.73, -0.010),
             ring(0.061, 0.56, 0.50, -0.014), ring(0.064, 0.30, 0.24, -0.016)]
    bm = bmesh.new()
    bm_loft_closed_grid(bm, rings, cap_start=True, cap_end=True)
    housing = create_mesh_object("MirrorShell", bm, ["CarPaint", "CarTrim"])
    # The underside, between 222 and 318 degrees round each ring, is black.
    for face in housing.data.polygons:
        if all(sides * 0.61 <= v % sides <= sides * 0.89 for v in face.vertices):
            face.material_index = 1
    parts = [finish(housing, 50.0)]
    # The glass, a little proud of the rear face.
    bm = bmesh.new()
    bm_loft_closed_grid(bm, [ring(-0.0585, 0.85, 0.79), ring(-0.048, 0.87, 0.81)], cap_start=True, cap_end=True)
    parts.append(finish(create_mesh_object("MirrorGlass", bm, ["CarChrome"]), 50.0))
    # Foot and arm: planted on the door's belt line, reaching up into the housing.
    root = glass_side(sx, 0.500, 0.03)
    parts.append(tube("MirrorFoot", [root + Vector((-sx * 0.020, 0, -0.008)), root + Vector((sx * 0.012, 0, 0.012))],
                      [0.050, 0.040], "CarTrim", 14))
    parts.append(tube("MirrorArm", [root, Vector((sx * 0.860, 0.486, 0.972)), Vector((sx * 0.925, 0.474, 1.000))],
                      [0.036, 0.026, 0.030], "CarTrim", 14))
    return parts


def build_door(front, is_left):
    sx = -1.0 if is_left else 1.0
    name = f"Door_{'F' if front else 'R'}{'L' if is_left else 'R'}"
    parts = []

    if front:
        low_y0 = lambda z: FRONT_DOOR_Y0 + GAP
        low_y1 = lambda z: FRONT_DOOR_Y1 - GAP
        win_y0 = lambda t: B_PILLAR[1] + GAP
        win_y1 = lambda t: front_edge_y(t) - A_WIDTH - GAP
        hinge_y = FRONT_DOOR_Y1 - 0.020
    else:
        low_y0 = lambda z: rear_door_edge(z) + GAP
        low_y1 = lambda z: FRONT_DOOR_Y0 - GAP
        win_y0 = lambda t: rear_window_edge_y(t) + GAP
        win_y1 = lambda t: B_PILLAR[0] - GAP
        hinge_y = FRONT_DOOR_Y0 - 0.024

    # ---- lower door: skin, with the trim card on the inside
    def lower(a, v):
        y = lerp(low_y0(0.6), low_y1(0.6), a)
        for _ in range(12):
            z = lerp(SILL_TOP, belt_z(y), v)
            y = lerp(low_y0(z), low_y1(z), a)
        return side_point(sx, y, lerp(SILL_TOP, belt_z(y), v))

    parts.append(shell(f"{name}_Skin", grid_of(lower, lin(0.0, 1.0, 30), lin(0.0, 1.0, 18)), thickness=0.060,
                       inner="CarInterior"))
    mid_y0, mid_y1 = low_y0(0.62), low_y1(0.62)
    inner_x = side_x((mid_y0 + mid_y1) / 2, 0.60) - 0.060
    parts.append(rounded_box(f"{name}_Armrest", sx * (inner_x - 0.040), sx * (inner_x + 0.008),
                             lerp(mid_y0, mid_y1, 0.12), lerp(mid_y0, mid_y1, 0.80), 0.575, 0.625, "CarLeather", 0.018))
    parts.append(rounded_box(f"{name}_Pocket", sx * (inner_x - 0.022), sx * (inner_x + 0.008),
                             lerp(mid_y0, mid_y1, 0.15), lerp(mid_y0, mid_y1, 0.85), 0.35, 0.43, "CarTrim", 0.012))

    # ---- window frame and glass
    top = RAIL_T - 0.006
    bar = 0.034

    def frame(label, a0, a1, t0, t1, nu, nt):
        grid = grid_of(lambda a, t: glass_side(sx, lerp(a0(t), a1(t), a), t), lin(0.0, 1.0, nu), lin(t0, t1, nt))
        parts.append(shell(f"{name}_{label}", grid, thickness=0.030, outer="CarTrim", inner="CarTrim"))

    frame("FrameRear", win_y0, lambda t: win_y0(t) + bar, 0.0, top, 3, 15)
    frame("FrameFront", lambda t: win_y1(t) - bar, win_y1, 0.0, top, 3, 15)
    frame("FrameTop", win_y0, win_y1, top - 0.065, top, 20, 3)
    frame("FrameSill", win_y0, win_y1, 0.0, 0.040, 20, 3)
    glass = grid_of(lambda a, t: glass_side(sx, lerp(win_y0(t) + bar - 0.008, win_y1(t) - bar + 0.008, a), t),
                    lin(0.0, 1.0, 18), lin(0.025, top - 0.050, 14))
    normals = inward_normals(glass)
    parts.append(sheet(f"{name}_Glass", [[p + n * 0.012 for p, n in zip(row, line)]
                                         for row, line in zip(glass, normals)]))

    # ---- handle, near the rear edge below the window
    handle_z = 0.805
    h0 = low_y0(handle_z) + 0.070
    # A rounded bar whose ends turn into the door.
    path = [side_point(sx, h0 + dy, handle_z) + Vector((sx * out, 0, 0)) for dy, out in
            ((0.000, -0.006), (0.012, 0.012), (0.035, 0.018), (0.082, 0.020), (0.130, 0.018), (0.153, 0.012),
             (0.165, -0.006))]
    parts.append(tube(f"{name}_Handle", path, [0.010, 0.013, 0.014, 0.014, 0.014, 0.013, 0.010], "CarChrome", 12))

    if front:
        parts.extend(build_mirror(sx))

    hinge = Vector((sx * (side_x(hinge_y, 0.56) - 0.030), hinge_y, 0.56))
    return assemble(name, parts, hinge)


def build_hood():
    gap_u = GAP / 0.75
    us = lin(-HOOD_U + gap_u, HOOD_U - gap_u, 29)
    skin = shell("Hood_Skin", grid_of(top_point, us, lin(HOOD_Y0 + GAP, HOOD_Y1 - GAP, 34)), thickness=0.022)
    # Hinged along its back edge, below the windshield.
    hinge_y = HOOD_Y0 + 0.012
    return assemble("Hood", [skin], Vector((0.0, hinge_y, belt_z(hinge_y) - 0.004)))


def build_trunk():
    gap_u = GAP / 0.75
    us = lin(-TRUNK_U + gap_u, TRUNK_U - gap_u, 23)
    # One sheet over the deck and down the upper part of the tail.
    rows = [[top_point(u, y) for u in us] for y in lin(TRUNK_Y0 - GAP, Y_TAIL, 16)]
    rows += [[cap_point(-1, u, v) for u in us] for v in lin(1.0, TRUNK_V, 9)[1:]]
    parts = [shell("Trunk_Skin", rows, thickness=0.022)]
    plate = grid_of(lambda u, v: cap_point(-1, u, v), lin(-0.28, 0.28, 11), lin(0.70, 0.88, 4))
    parts.append(shell("Trunk_Plate", plate, thickness=0.014, outer="CarChrome", inner="CarChrome", lift=0.008))
    hinge_y = TRUNK_Y0 - 0.014
    return assemble("Trunk", parts, Vector((0.0, hinge_y, belt_z(hinge_y) - 0.002)))


# ---------------------------------------------------------------- wheels (origin at axle)

def build_wheel(name, center, is_left):
    out_sign = -1.0 if is_left else 1.0
    half_w = WHEEL_W * 0.5
    rim_r = 0.215
    tire_r = WHEEL_R

    parts = []

    profile = [
        (-half_w * 0.82, rim_r - 0.005),
        (-half_w * 0.96, rim_r + 0.035),
        (-half_w * 1.00, (rim_r + tire_r) * 0.52),
        (-half_w * 0.93, tire_r - 0.018),
        (-half_w * 0.72, tire_r),
        (0.0,            tire_r + 0.004),
        (half_w * 0.72,  tire_r),
        (half_w * 0.93,  tire_r - 0.018),
        (half_w * 1.00,  (rim_r + tire_r) * 0.52),
        (half_w * 0.96,  rim_r + 0.035),
        (half_w * 0.82,  rim_r - 0.005),
    ]
    n_seg = 32
    bm = bmesh.new()
    rings = []
    for i in range(n_seg):
        ang = 2.0 * math.pi * i / n_seg
        ca, sa = math.cos(ang), math.sin(ang)
        rings.append([bm.verts.new(Vector((px, pr * ca, pr * sa))) for (px, pr) in profile])
    n_p = len(profile)
    for i in range(n_seg):
        r0 = rings[i]
        r1 = rings[(i + 1) % n_seg]
        for j in range(n_p):
            jn = (j + 1) % n_p
            try:
                f = bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
                f.material_index = 0
            except ValueError:
                pass
    tire = create_mesh_object(f"{name}_Tire", bm, ["CarTire"])
    apply_modifiers_and_transforms(tire, bevel_width=0.0, subsurf_levels=1)
    parts.append(tire)

    bm = bmesh.new()
    lip_profile = [
        (out_sign * (half_w * 0.86), rim_r - 0.016),
        (out_sign * (half_w * 0.90), rim_r + 0.006),
        (out_sign * (half_w * 0.65), rim_r + 0.006),
        (-out_sign * (half_w * 0.80), rim_r + 0.002),
        (-out_sign * (half_w * 0.80), rim_r - 0.016),
    ]
    if out_sign < 0:
        lip_profile = list(reversed(lip_profile))
    lrings = []
    for i in range(n_seg):
        ang = 2.0 * math.pi * i / n_seg
        ca, sa = math.cos(ang), math.sin(ang)
        lrings.append([bm.verts.new(Vector((px, pr * ca, pr * sa))) for (px, pr) in lip_profile])
    nl = len(lip_profile)
    for i in range(n_seg):
        r0 = lrings[i]
        r1 = lrings[(i + 1) % n_seg]
        for j in range(nl):
            jn = (j + 1) % nl
            try:
                f = bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
                f.material_index = 0
            except ValueError:
                pass

    bm_add_cylinder(bm, Vector((out_sign * (half_w * 0.38), 0.0, 0.0)), 0.058, 0.075, segments=20, axis='X', mat_idx=0)
    bm_add_cylinder(bm, Vector((out_sign * (half_w * 0.72), 0.0, 0.0)), 0.032, 0.018, segments=16, axis='X', mat_idx=2)

    for k in range(5):
        base_ang = 2.0 * math.pi * k / 5.0
        for off in (-0.11, 0.11):
            a_in = base_ang + off * 0.35
            a_out = base_ang + off
            p_in = Vector((out_sign * (half_w * 0.50), 0.048 * math.cos(a_in), 0.048 * math.sin(a_in)))
            p_out = Vector((out_sign * (half_w * 0.74), (rim_r - 0.01) * math.cos(a_out), (rim_r - 0.01) * math.sin(a_out)))
            mid = (p_in + p_out) * 0.5
            vec = p_out - p_in
            length = vec.length
            rot_q = Vector((0, 1, 0)).rotation_difference(vec.normalized())
            mat = Matrix.Translation(mid) @ rot_q.to_matrix().to_4x4() @ Matrix.Diagonal((0.022, length, 0.024, 1.0))
            res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
            for v in res["verts"]:
                for f in v.link_faces:
                    f.material_index = 0

        lug_a = base_ang + math.pi / 5.0
        lug_pos = Vector((out_sign * (half_w * 0.64), 0.040 * math.cos(lug_a), 0.040 * math.sin(lug_a)))
        bm_add_cylinder(bm, lug_pos, 0.008, 0.024, segments=6, axis='X', mat_idx=2)

    bm_add_cylinder(bm, Vector((-out_sign * 0.015, 0.0, 0.0)), 0.155, 0.022, segments=24, axis='X', mat_idx=3)

    rim = create_mesh_object(f"{name}_Rim", bm, ["CarRim", "CarTrim", "CarChrome", "CarBrakeDisc"])
    apply_modifiers_and_transforms(rim, bevel_width=0.003, bevel_segments=1, subsurf_levels=0)
    parts.append(rim)

    wheel = parts[0]
    wheel.name = name
    join_objects(wheel, parts[1:])
    wheel.location = Vector(center)
    wheel.rotation_euler = (0.0, 0.0, 0.0)
    wheel.scale = (1.0, 1.0, 1.0)
    add_box_uvs(wheel)
    return wheel


# ---------------------------------------------------------------- interior

def build_interior():
    parts = []

    # ---- 1. Cabin floor carpet, center console, shifter, pedals, rear parcel shelf, rearview mirror ----
    bm = bmesh.new()
    # Floor carpet (stops at Y=-0.84 strictly ahead of rear wheel-well tubs!)
    bm_add_box(bm, -0.78, 0.78, -0.84, 0.75, 0.24, 0.265, mat_idx=0)
    # Narrow rear footwell/trunk floor between rear wheel-well bulkheads (|X| <= 0.43)
    bm_add_box(bm, -0.43, 0.43, -1.22, -0.82, 0.24, 0.265, mat_idx=0)
    # Center console & padded armrest
    bm_add_box(bm, -0.13, 0.13, -0.45, 0.52, 0.25, 0.50, mat_idx=0)
    bm_add_box(bm, -0.12, 0.12, -0.38, 0.04, 0.50, 0.555, mat_idx=1)
    bm_add_cylinder(bm, Vector((0.0, 0.22, 0.56)), 0.012, 0.12, segments=12, axis='Z', mat_idx=3)
    bm_add_cylinder(bm, Vector((0.0, 0.22, 0.63)), 0.024, 0.045, segments=14, axis='Z', mat_idx=1)
    # Shelf closing the gap between the dashboard and the foot of the windshield
    bm_add_box(bm, -0.72, 0.72, 0.56, 0.76, 0.825, 0.862, mat_idx=0)
    # Rear bulkhead (strictly between wheel wells |X|<=0.43) and the parcel shelf under the rear window
    bm_add_box(bm, -0.43, 0.43, -1.24, -1.18, 0.25, 0.90, mat_idx=0)
    bm_add_box(bm, -0.70, 0.70, -1.67, -1.19, 0.862, 0.893, mat_idx=0)
    # Boxes under the front seats and the rear bench, so they stand on the floor
    for sx in (-1.0, 1.0):
        bm_add_box(bm, sx * 0.38 - 0.19, sx * 0.38 + 0.19, -0.27, 0.10, 0.26, 0.33, mat_idx=2)
    bm_add_box(bm, -0.40, 0.40, -1.06, -0.66, 0.26, 0.33, mat_idx=0)
    # Foot pedals
    bm_add_box(bm, -0.46, -0.37, 0.54, 0.58, 0.33, 0.42, mat_idx=3)
    bm_add_box(bm, -0.31, -0.25, 0.55, 0.59, 0.30, 0.43, mat_idx=3)
    # Rearview mirror (its stalk is added below, reaching the windshield)
    bm_add_box(bm, -0.105, 0.105, 0.28, 0.315, 1.20, 1.255, mat_idx=2)

    base = create_mesh_object("Interior_Base", bm, ["CarInterior", "CarLeather", "CarTrim", "CarChrome", "CarGlass"])
    apply_modifiers_and_transforms(base, bevel_width=0.008, bevel_segments=2, subsurf_levels=0)
    parts.append(base)

    mount = end_window(True, 0.0, 0.80)
    parts.append(tube("MirrorStem", [(0.0, 0.30, 1.245), mount + Vector((0.0, -0.012, -0.006))], 0.014, "CarTrim"))
    for x, z in ((-0.415, 0.37), (-0.28, 0.36)):
        parts.append(tube("PedalArm", [(x, 0.56, z), (x, 0.75, z + 0.10)], 0.010, "CarTrim"))

    # ---- 2. Sculpted Smooth Dashboard + Instrument Binnacle + Infotainment (strictly inside cowl!) ----
    bm = bmesh.new()
    bm_add_box(bm, -0.73, 0.73, 0.38, 0.75, 0.64, 0.835, mat_idx=0)
    bm_add_box(bm, -0.71, 0.71, 0.46, 0.61, 0.50, 0.65, mat_idx=0)
    bm_add_box(bm, -0.55, -0.21, 0.35, 0.54, 0.82, 0.895, mat_idx=0)
    dash = create_mesh_object("Interior_Dash", bm, ["CarInterior"])
    apply_modifiers_and_transforms(dash, bevel_width=0.022, bevel_segments=2, subsurf_levels=2)
    parts.append(dash)

    # Crisp instrument face & center screen (kept un-subsurfed for clean edges)
    bm = bmesh.new()
    bm_add_box(bm, -0.53, -0.23, 0.345, 0.38, 0.76, 0.89, mat_idx=0)
    bm_add_box(bm, -0.135, 0.135, 0.36, 0.41, 0.73, 0.89, mat_idx=0)
    bm_add_box(bm, -0.12, 0.12, 0.352, 0.365, 0.745, 0.875, mat_idx=1)
    screens = create_mesh_object("Interior_Screens", bm, ["CarTrim", "CarGlass"])
    apply_modifiers_and_transforms(screens, bevel_width=0.006, bevel_segments=2, subsurf_levels=0)
    parts.append(screens)

    # ---- 3. Steering Column & 3-Spoke Steering Wheel ----
    sw_center = Vector((-0.38, 0.25, 0.79))
    sw_tilt = math.radians(-22.0)
    sw_rot = Matrix.Rotation(sw_tilt, 4, 'X')

    bm = bmesh.new()
    col_mat = Matrix.Translation(sw_center) @ sw_rot @ Matrix.Translation((0, 0.14, 0)) @ Matrix.Rotation(math.pi / 2, 4, 'X')
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=16, radius1=0.036, radius2=0.044, depth=0.28, matrix=col_mat)
    for v in res["verts"]:
        for f in v.link_faces:
            f.material_index = 1

    n_maj, n_min = 28, 12
    R, r_tube = 0.172, 0.018
    trings = []
    for i in range(n_maj):
        a = 2.0 * math.pi * i / n_maj
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for j in range(n_min):
            b = 2.0 * math.pi * j / n_min
            cb, sb = math.cos(b), math.sin(b)
            local_p = Vector(((R + r_tube * cb) * ca, r_tube * sb, (R + r_tube * cb) * sa))
            ring.append(bm.verts.new(sw_center + (sw_rot @ local_p)))
        trings.append(ring)
    for i in range(n_maj):
        r0 = trings[i]
        r1 = trings[(i + 1) % n_maj]
        for j in range(n_min):
            jn = (j + 1) % n_min
            try:
                f = bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
                f.material_index = 0
            except ValueError:
                pass

    hub_mat = Matrix.Translation(sw_center) @ sw_rot @ Matrix.Rotation(math.pi / 2, 4, 'X')
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=18, radius1=0.062, radius2=0.056, depth=0.045, matrix=hub_mat)
    for v in res["verts"]:
        for f in v.link_faces:
            f.material_index = 1

    for sp_ang in (0.0, math.pi, -math.pi / 2.0):
        dx = math.cos(sp_ang) * 0.095
        dz = math.sin(sp_ang) * 0.095
        s_rot = Matrix.Rotation(-sp_ang, 4, 'Y')
        s_mat = Matrix.Translation(sw_center) @ sw_rot @ Matrix.Translation((dx, 0.008, dz)) @ s_rot @ Matrix.Diagonal((0.12, 0.018, 0.028, 1.0))
        res = bmesh.ops.create_cube(bm, size=1.0, matrix=s_mat)
        for v in res["verts"]:
            for f in v.link_faces:
                f.material_index = 2

    sw_obj = create_mesh_object("Interior_SteeringWheel", bm, ["CarLeather", "CarTrim", "CarChrome"])
    apply_modifiers_and_transforms(sw_obj, bevel_width=0.003, bevel_segments=1, subsurf_levels=0)
    # Its own object, with the origin at the hub, so the game can turn it about the column.
    sw_obj.name = "SteeringWheel"
    sw_obj.data.name = "SteeringWheel"
    for v in sw_obj.data.vertices:
        v.co -= sw_center
    sw_obj.data.update()
    sw_obj.location = sw_center
    add_box_uvs(sw_obj)

    # ---- 4. Soft Contoured Front Bucket Seats ----
    for sx in (-1.0, 1.0):
        cx = sx * 0.38
        # Build cushion, backrest, and headrest as separate smooth subsurfed cushions (no harsh box intersections)
        for part_name, mat_xform in [
            ("Cushion", Matrix.Translation((cx, -0.08, 0.375)) @ Matrix.Diagonal((0.48, 0.48, 0.12, 1.0))),
            ("Backrest", Matrix.Translation((cx, -0.30, 0.70)) @ Matrix.Rotation(math.radians(14.0), 4, 'X') @ Matrix.Diagonal((0.46, 0.13, 0.58, 1.0))),
            ("Headrest", Matrix.Translation((cx, -0.375, 1.075)) @ Matrix.Rotation(math.radians(8.0), 4, 'X') @ Matrix.Diagonal((0.23, 0.11, 0.16, 1.0))),
        ]:
            bm = bmesh.new()
            bmesh.ops.create_cube(bm, size=1.0, matrix=mat_xform)
            s_part = create_mesh_object(f"Seat_{part_name}", bm, ["CarLeather"])
            apply_modifiers_and_transforms(s_part, bevel_width=0.030, bevel_segments=2, subsurf_levels=2)
            parts.append(s_part)
        # Chrome headrest posts
        bm = bmesh.new()
        for px in (-0.055, 0.055):
            bm_add_cylinder(bm, Vector((cx + px, -0.365, 0.98)), 0.008, 0.09, segments=10, axis='Z', mat_idx=0)
        posts = create_mesh_object("SeatPosts", bm, ["CarChrome"])
        apply_modifiers_and_transforms(posts)
        parts.append(posts)

    # ---- 5. Rear Bench Seat (fits cleanly between rear wheel-well bulkheads |X| <= 0.43!) ----
    for mat_xform in [
        Matrix.Translation((0.0, -0.86, 0.37)) @ Matrix.Diagonal((0.86, 0.44, 0.14, 1.0)),
        Matrix.Translation((0.0, -1.08, 0.66)) @ Matrix.Rotation(math.radians(16.0), 4, 'X') @ Matrix.Diagonal((0.86, 0.13, 0.54, 1.0)),
    ]:
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0, matrix=mat_xform)
        rb = create_mesh_object("RearBench", bm, ["CarLeather"])
        apply_modifiers_and_transforms(rb, bevel_width=0.032, bevel_segments=2, subsurf_levels=2)
        parts.append(rb)

    # Rear headrests on their posts
    for x in (-0.25, 0.25):
        parts.append(rounded_box("RearHeadrest", x - 0.11, x + 0.11, -1.22, -1.14, 0.95, 1.06, "CarLeather", 0.03))
        parts.append(tube("RearPost", [(x, -1.17, 0.88), (x, -1.18, 0.97)], 0.009, "CarChrome"))

    interior = parts[0]
    interior.name = "Interior"
    join_objects(interior, parts[1:])
    add_box_uvs(interior)
    return interior, sw_obj


# ---------------------------------------------------------------- empties

def add_empty(name, location, rotation_euler=(0.0, 0.0, 0.0)):
    empty = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(empty)
    empty.empty_display_type = 'ARROWS'
    empty.empty_display_size = 0.25
    empty.location = Vector(location)
    empty.rotation_euler = Euler(rotation_euler, 'XYZ')
    return empty


# ---------------------------------------------------------------- export & preview renders

def export_fbx(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    added = []
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            mod = obj.modifiers.new("Export Triangulate", 'TRIANGULATE')
            mod.quad_method = 'FIXED'
            mod.ngon_method = 'BEAUTY'
            mod.keep_custom_normals = True
            added.append((obj, mod))

    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=False,
        object_types={'EMPTY', 'MESH'},
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward='Z',
        axis_up='Y',
        bake_space_transform=True,
        mesh_smooth_type='FACE',
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
        use_custom_props=True,
    )
    for obj, mod in added:
        obj.modifiers.remove(mod)
    print(f"Exported FBX: {path}")


def render_previews(out_dir):
    os.makedirs(out_dir, exist_ok=True)
    scene = bpy.context.scene

    engine = 'BLENDER_EEVEE'
    try:
        bpy.ops.preferences.addon_enable(module='cycles')
        scene.render.engine = 'CYCLES'
        scene.cycles.device = 'CPU'
        scene.cycles.samples = 32
        scene.cycles.use_denoising = False
        engine = 'CYCLES'
    except Exception:
        scene.render.engine = 'BLENDER_EEVEE'

    scene.render.resolution_x = 960
    scene.render.resolution_y = 540
    scene.render.image_settings.file_format = 'PNG'

    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    if world.node_tree is None:
        world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.72, 0.76, 0.82, 1.0)
        bg.inputs[1].default_value = 0.9

    bpy.ops.mesh.primitive_plane_add(size=24.0, location=(0.0, 0.0, 0.0))
    floor = bpy.context.active_object
    floor_mat = bpy.data.materials.new("PreviewFloor")
    if floor_mat.node_tree is None:
        floor_mat.use_nodes = True
    bsdf = floor_mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.48, 0.50, 0.52, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.7
    floor.data.materials.append(floor_mat)

    def add_light(name, kind, loc, energy, size=3.0, rot=(0, 0, 0)):
        ldata = bpy.data.lights.new(name=name, type=kind)
        ldata.energy = energy
        if kind == 'AREA':
            ldata.size = size
        lobj = bpy.data.objects.new(name=name, object_data=ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(loc)
        lobj.rotation_euler = Euler(rot, 'XYZ')

    add_light("KeySun", 'SUN', (5, 5, 8), 3.0, rot=(math.radians(48), math.radians(15), math.radians(140)))
    add_light("FillArea", 'AREA', (-5, 3, 4), 250.0, size=4.0, rot=(math.radians(60), 0, math.radians(-115)))
    add_light("RimArea", 'AREA', (3, -5, 3.5), 180.0, size=3.5, rot=(math.radians(65), 0, math.radians(30)))

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 42.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    def point_cam(loc, target, lens=42.0):
        cam_data.lens = lens
        cam_obj.location = Vector(loc)
        direction = Vector(target) - Vector(loc)
        cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()

    cam_int = bpy.data.objects.get("CameraInterior")
    int_loc = tuple(cam_int.location) if cam_int else (-0.38, -0.08, 1.12)

    shots = [
        ("preview_front34.png",   (-3.8, 4.1, 1.60), (0.0, 0.15, 0.62), 42.0, False),
        ("preview_rear34.png",    (3.8, -4.1, 1.60), (0.0, -0.15, 0.65), 42.0, False),
        ("preview_side.png",      (-6.8, 0.0, 0.90), (0.0, 0.0, 0.68), 48.0, False),
        ("preview_door_open.png", (-3.4, -2.2, 1.65), (-0.15, -0.1, 0.72), 34.0, True),
        ("preview_interior.png",  int_loc, (int_loc[0] + 0.05, int_loc[1] + 2.5, int_loc[2] - 0.18), 24.0, False),
    ]

    def swing(open_parts):
        for name, axis, degrees in (("Door_FL", 2, -62.0), ("Door_RL", 2, -62.0), ("Hood", 0, 48.0),
                                    ("Trunk", 0, -62.0)):
            bpy.data.objects[name].rotation_euler[axis] = math.radians(degrees) if open_parts else 0.0

    for filename, loc, target, lens, open_door in shots:
        swing(open_door)
        point_cam(loc, target, lens)
        out_path = os.path.join(out_dir, filename)
        scene.render.filepath = out_path
        bpy.ops.render.render(write_still=True)
        print(f"Rendered ({engine}): {out_path}")

    swing(False)


# ---------------------------------------------------------------- main

def build_car():
    init_scene()

    body = build_body()
    openings = [build_door(front, left) for front in (True, False) for left in (True, False)]
    openings += [build_hood(), build_trunk()]

    wheel_fl = build_wheel("Wheel_FL", (-WHEEL_X, FRONT_Y, WHEEL_R), is_left=True)
    wheel_fr = build_wheel("Wheel_FR", (WHEEL_X,  FRONT_Y, WHEEL_R), is_left=False)
    wheel_rl = build_wheel("Wheel_RL", (-WHEEL_X, REAR_Y,  WHEEL_R), is_left=True)
    wheel_rr = build_wheel("Wheel_RR", (WHEEL_X,  REAR_Y,  WHEEL_R), is_left=False)

    interior, steering_wheel = build_interior()

    add_empty("DriverSeat", (-0.38, -0.05, 0.43))
    add_empty("ExitPoint", (-1.45, -0.32, 0.05))
    add_empty("CameraInterior", (-0.38, -0.08, 1.12))

    bpy.context.view_layer.update()
    all_meshes = [body, *openings, wheel_fl, wheel_fr, wheel_rl, wheel_rr, interior, steering_wheel]
    total_verts = sum(len(o.data.vertices) for o in all_meshes)
    total_polys = sum(len(o.data.polygons) for o in all_meshes)
    xs, ys, zs = [], [], []
    for o in all_meshes:
        for corner in o.bound_box:
            wc = o.matrix_world @ Vector(corner)
            xs.append(wc.x)
            ys.append(wc.y)
            zs.append(wc.z)
    print(f"Car built: {len(all_meshes)} mesh objects, {total_verts} verts, {total_polys} polys.")
    print(f"Bounds: X=[{min(xs):.3f}, {max(xs):.3f}] ({max(xs)-min(xs):.3f} m), "
          f"Y=[{min(ys):.3f}, {max(ys):.3f}] ({max(ys)-min(ys):.3f} m), "
          f"Z=[{min(zs):.3f}, {max(zs):.3f}] ({max(zs)-min(zs):.3f} m)")
    for o in bpy.data.objects:
        print(f"  {o.type:5s} {o.name:16s} loc=({o.location.x:+.3f}, {o.location.y:+.3f}, {o.location.z:+.3f}) "
              f"rot=({o.rotation_euler.x:.2f},{o.rotation_euler.y:.2f},{o.rotation_euler.z:.2f}) "
              f"scale=({o.scale.x:.2f},{o.scale.y:.2f},{o.scale.z:.2f})")


def parse_args():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_FBX, help="Output FBX path")
    parser.add_argument("--render", default=None, help="Directory to render preview PNGs")
    return parser.parse_args(argv)


if __name__ == "__main__":
    args = parse_args()
    build_car()
    export_fbx(args.out)
    if args.render:
        render_previews(args.render)
