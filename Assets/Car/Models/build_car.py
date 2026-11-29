"""Builds a smooth, enterable, drivable modern coupe/sedan in Blender and exports Assets/Car/Models/Car.fbx.

Run headless:
    blender -b --factory-startup -P Assets/Car/Models/build_car.py
Optional preview renders:
    blender -b --factory-startup -P Assets/Car/Models/build_car.py -- --render /path/to/preview_dir

Conventions (matches Real-House export_model.py / Unity ModelImporter with bakeAxisConversion=true):
- 1 unit = 1 metre (METRIC, scale_length = 1.0).
- Blender +Y = car forward  -> Unity +Z (transform.forward)
- Blender +X = car right    -> Unity +X (transform.right)
- Blender -X = car left     -> Unity -X (driver side, LHD)
- Blender +Z = up           -> Unity +Y (ground at Z = 0.0)
- All mesh transforms applied (rotation = 0, scale = 1).
- Separate objects:
    Body
    Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR   (origin at each wheel's axle center)
    Door_L, Door_R                           (origin at each door's front hinge)
    Interior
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

DOOR_Y0 = -0.58         # rear edge of door opening
DOOR_Y1 = 0.62          # front edge of door opening
HINGE_X = 0.860
HINGE_Y = 0.600
HINGE_Z = 0.560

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


# ---------------------------------------------------------------- car body & shared greenhouse geometry

ARCH_R = 0.398          # circular painted fender arch radius (~6.8 cm clearance over 0.33 m tire)
ARCH_CENTER_Z = 0.335   # slightly above axle for even visual clearance at resting suspension
ARCH_FILLET_OUT = 0.044 # smooth tangent transition distance beyond ARCH_R into rocker/bumper base


def smax(a, b, k=0.06):
    """C-infinity smooth maximum to eliminate creases where body stations lift over wheel arches."""
    return 0.5 * (a + b + math.sqrt((a - b) * (a - b) + k * k))


def side_barrel_x(x_shoulder, x_mid, x_rocker, z, z_bot_base, z_shoulder):
    """Evaluates a single smooth continuous side-body barrel profile X(z).
    Evaluating every fender station (including the arch lip and mid-body) on this exact surface
    guarantees zero pinch, fold, or dent above the wheel wells and exact flushness with the doors."""
    span = max(0.05, z_shoulder - z_bot_base)
    h = max(0.0, min(1.0, (z - z_bot_base) / span))
    x_lin = x_rocker * (1.0 - h) + x_shoulder * h
    belly = x_mid - (0.5 * (x_rocker + x_shoulder))
    return x_lin + belly * (4.0 * h * (1.0 - h)) * (1.0 - 0.10 * h)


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


# ---- Shared Greenhouse Curves (Roof + A/B/C Pillars + All Glass share these exact equations) ----

ROOF_Y_REAR = -1.000
ROOF_Y_FRONT = 0.240
ROOF_THICK = 0.036


def roof_center_z(y):
    dy = (y + 0.38) / 0.68
    return 1.384 - 0.044 * (dy * dy)


def roof_rail_x(y):
    dy = (y + 0.38) / 0.68
    return 0.648 - 0.056 * (dy * dy)


def roof_rail_z(y):
    return roof_center_z(y) - 0.034


def roof_header_y(y_center, u_norm, is_rear):
    """Curved planform for front/rear roof headers (u_norm in [-1, 1])."""
    if is_rear:
        return y_center + 0.024 * (u_norm * u_norm)
    return y_center - 0.024 * (u_norm * u_norm)


def pillar_curve(p_bot, p_top, v, bow_x=0.014, bow_z=0.0):
    """Smooth parametric centerline for A, B, or C pillar (v in [0, 1], 0=beltline, 1=roof)."""
    c = p_bot.lerp(p_top, v)
    out_s = 1.0 if c.x >= 0.0 else -1.0
    s = math.sin(max(0.0, min(1.0, v)) * math.pi)
    c.x += out_s * bow_x * s
    c.z += bow_z * s
    return c


def a_pillar_pt(sx, v):
    # Base plunges solidly into FrontClip cowl/fender top (Y=0.672, |X|=0.752) with zero floating cap
    p_bot = Vector((sx * 0.752, 0.672, 0.850))
    p_top = Vector((sx * 0.588, roof_header_y(ROOF_Y_FRONT, 1.0, is_rear=False) - 0.004,
                    roof_rail_z(ROOF_Y_FRONT) - 0.015))
    return pillar_curve(p_bot, p_top, v, bow_x=0.014, bow_z=0.008)


def b_pillar_pt(sx, v):
    y_top = -0.570
    # Base plunges solidly into RearClip quarter shoulder (Y=-0.598, |X|=0.768) with zero protruding stub
    p_bot = Vector((sx * 0.768, -0.598, 0.848))
    p_top = Vector((sx * (roof_rail_x(y_top) - 0.016), y_top, roof_rail_z(y_top) - 0.015))
    return pillar_curve(p_bot, p_top, v, bow_x=0.014, bow_z=0.0)


def c_pillar_pt(sx, v):
    y_top = roof_header_y(ROOF_Y_REAR, 1.0, is_rear=True) - 0.002
    # Base embeds flush into rear deck/quarter shoulder (|X|=0.728, Y=-1.71) with zero overhanging nub
    p_bot = Vector((sx * 0.728, -1.710, 0.875))
    p_top = Vector((sx * (roof_rail_x(ROOF_Y_REAR) - 0.014), y_top, roof_rail_z(ROOF_Y_REAR) - 0.015))
    return pillar_curve(p_bot, p_top, v, bow_x=0.015, bow_z=0.014)


def build_sculpted_section(name, stations, mat_name="CarPaint", mirror_x=True,
                           subsurf=2, close_front=False, close_rear=False):
    """Builds a smooth half-car lofted solid (X >= 0) mirrored across X=0.
    Uses smooth holding loops + Catmull-Clark Subsurf WITHOUT angle-triggered Bevel so
    fender/hood surfaces stay C2-continuous with zero pinch, crease, or bevel overlap."""
    bm = bmesh.new()
    grid = []
    for st in stations:
        y = st["y"]
        y_side = st.get("y_side", y)
        y_hood = y * 0.65 + y_side * 0.35
        x_hood = st["x_hood"]
        x_sh = st["x_shoulder"]
        x_mid = st["x_mid"]
        x_lip = st["x_lip"]
        z_top = st["z_top"]
        z_hood = st["z_hood"]
        z_sh = st["z_shoulder"]
        z_mid = st["z_mid"]
        z_bot = st["z_bot"]
        in_arch = st.get("in_arch", False)
        x_in = st.get("x_inner", max(0.20, x_mid - 0.24))
        z_under = st.get("z_under", min(z_bot + 0.02, 0.23))

        if in_arch:
            # Clean rolled painted arch flange (18 mm inward), then step radially CLEARLY OUTSIDE
            # the wheel-well liner (r = ARCH_R + 55 mm) with tight corner holding points around x_in
            # so Catmull-Clark subsurf NEVER rounds into the WheelDrum pocket (|X| >= 0.44)!
            p_roll = Vector((x_lip - 0.018, y_side, z_bot + 0.004))
            z_cav = st.get("z_cav", min(z_sh - 0.012, z_bot + 0.055))
            p_cav_out = Vector((x_lip - 0.019, y_side, z_cav))
            p_cav_h1 = Vector((x_in + 0.030, y_side, z_cav))
            p_cav_in = Vector((x_in, y_side, z_cav))
            p_cav_h2 = Vector((x_in, y_side, max(z_under + 0.02, z_cav - 0.035)))
            p_in_bot = Vector((x_in, y_side, max(z_under, 0.24)))
            p_center_bot = Vector((0.0, y, max(z_under, 0.24)))
        else:
            p_roll = Vector((x_lip - 0.024, y_side, z_bot + 0.004))
            p_cav_out = Vector((x_lip - 0.055, y_side, z_bot + 0.012))
            p_cav_h1 = Vector((x_in + 0.040, y_side, z_bot + 0.015))
            p_cav_in = Vector((x_in, y_side, z_bot + 0.016))
            p_cav_h2 = Vector((x_in, y_side, z_under + 0.008))
            p_in_bot = Vector((x_in, y_side, z_under))
            p_center_bot = Vector((0.0, y, z_under))

        row = [
            Vector((0.0, y, z_top)),
            Vector((x_hood, y_hood, z_hood)),
            Vector((x_sh, y_side, z_sh)),
            Vector((x_mid, y_side, z_mid)),
            Vector((x_lip, y_side, z_bot)),
            p_roll,
            p_cav_out,
            p_cav_h1,
            p_cav_in,
            p_cav_h2,
            p_in_bot,
            p_center_bot,
        ]
        grid.append(row)

    vert_rows = bm_loft_grid(bm, grid, mat_idx=0)

    def cap_end_row(r, flip):
        # Clean quad triangulation of the 12-point cross section
        quads = [
            (r[0], r[1], r[10], r[11]),
            (r[1], r[2], r[8], r[10]),
            (r[8], r[9], r[10]),
            (r[2], r[3], r[6], r[8]),
            (r[6], r[7], r[8]),
            (r[3], r[4], r[5], r[6]),
        ]
        for q in quads:
            pts = list(reversed(q)) if flip else list(q)
            try:
                bm.faces.new(pts)
            except ValueError:
                pass

    if close_rear:
        cap_end_row(vert_rows[0], flip=True)
    if close_front:
        cap_end_row(vert_rows[-1], flip=False)

    obj = create_mesh_object(name, bm, [mat_name])
    apply_modifiers_and_transforms(
        obj,
        bevel_width=0.0,
        subsurf_levels=subsurf,
        mirror_x=mirror_x,
    )
    return obj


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


def build_body():
    parts = []

    def front_profile(y):
        t = max(0.0, min(1.0, (y - 0.62) / (2.20 - 0.62)))
        taper = 1.0 - 0.14 * (t ** 2.4)
        # Broad, gentle fender flare (no sharp localized bump!)
        flare = 0.024 * math.exp(-((y - FRONT_Y) / 0.44) ** 2)
        x_shoulder = 0.818 * taper + flare * 0.65
        x_mid = 0.885 * taper + flare
        x_rocker = 0.850 * taper + flare * 0.45
        z_bot_base = 0.210 + 0.075 * (t ** 2.6)
        z_top = 0.918 - 0.220 * (t ** 1.45)
        z_hood = z_top - 0.015
        z_shoulder = z_top - 0.042 + 0.012 * math.exp(-((y - FRONT_Y) / 0.48) ** 2)
        return t, taper, flare, x_shoulder, x_mid, x_rocker, z_bot_base, z_top, z_hood, z_shoulder

    def rear_profile(y):
        t = max(0.0, min(1.0, (-0.58 - y) / (-0.58 - (-2.16))))
        taper = 1.0 - 0.13 * (t ** 2.2)
        flare = 0.028 * math.exp(-((y - REAR_Y) / 0.44) ** 2)
        x_shoulder = 0.818 * taper + flare * 0.65
        x_mid = 0.885 * taper + flare
        x_rocker = 0.850 * taper + flare * 0.45
        z_bot_base = 0.210 + 0.105 * (t ** 2.4)
        z_top = 0.938 + 0.028 * math.sin(t * math.pi) - 0.068 * (t ** 3)
        z_hood = z_top - 0.016
        z_shoulder = 0.876 + 0.036 * math.sin(t * math.pi) - 0.062 * (t ** 3)
        return t, taper, flare, x_shoulder, x_mid, x_rocker, z_bot_base, z_top, z_hood, z_shoulder

    # ---- 1. Front clip (Y = +0.62 cowl to +2.20 rounded nose) with C2-smooth hood/fender & wheel arch ----
    front_ys = sorted(set(
        [0.620, 0.635, 0.675, 0.760, 0.840]
        + arch_station_ys(FRONT_Y)
        + [1.850, 1.960, 2.070, 2.145, 2.182, 2.200]
    ))
    front_stations = []
    for y in front_ys:
        t, taper, flare, x_sh, x_mid_max, x_rock, z_bot_base, z_top, z_hood, z_sh = front_profile(y)
        x_hood = 0.56 * taper
        z_bot = side_arch_z(y, FRONT_Y, base_z=z_bot_base)
        in_arch = abs(y - FRONT_Y) < (ARCH_R + ARCH_FILLET_OUT - 0.005)
        # Smooth C-infinity mid-body height lifting gently over the wheel arch
        base_z_mid = 0.545 - 0.085 * (t ** 1.8)
        z_mid = min(z_sh - 0.036, smax(base_z_mid, z_bot + 0.044, k=0.075))
        # Evaluate BOTH x_mid and x_lip on the EXACT SAME smooth barrel surface!
        x_mid_pt = side_barrel_x(x_sh, x_mid_max, x_rock, z_mid, z_bot_base, z_sh)
        x_lip_pt = side_barrel_x(x_sh, x_mid_max, x_rock, z_bot, z_bot_base, z_sh)

        # Rounded aerodynamic front planform sweep
        sweep = 0.0
        if y > 1.86:
            u = (y - 1.86) / (2.20 - 1.86)
            sweep = -0.14 * (u ** 1.8)
        if y >= 2.145:
            u = (y - 2.145) / (2.20 - 2.145)
            s_t = 1.0 - 0.24 * (u ** 1.4)
            x_sh *= s_t
            x_mid_pt *= s_t
            x_lip_pt *= s_t
            x_hood *= (1.0 - 0.26 * (u ** 1.4))
            z_top -= 0.065 * (u ** 1.5)
            z_hood -= 0.068 * (u ** 1.5)
            z_sh -= 0.075 * (u ** 1.5)
            z_mid -= 0.045 * (u ** 1.5)
            z_bot += 0.035 * (u ** 1.5)

        dy_arch = abs(y - FRONT_Y)
        in_arch = dy_arch < (ARCH_R + ARCH_FILLET_OUT + 0.015)
        r_cav = ARCH_R + 0.058
        z_cav_rad = ARCH_CENTER_Z + math.sqrt(max(0.0, r_cav * r_cav - dy_arch * dy_arch)) if dy_arch < r_cav else z_bot + 0.055
        z_cav = min(z_sh - 0.010, max(z_bot + 0.050, z_cav_rad))
        front_stations.append({
            "y": y,
            "y_side": y + sweep,
            "x_hood": x_hood,
            "x_shoulder": x_sh,
            "x_mid": x_mid_pt,
            "x_lip": x_lip_pt,
            "z_top": z_top,
            "z_hood": z_hood,
            "z_shoulder": z_sh,
            "z_mid": z_mid,
            "z_bot": z_bot,
            "in_arch": in_arch,
            "z_cav": z_cav,
            "x_inner": 0.36 if in_arch else max(0.20, x_mid_pt - 0.22),
            "z_under": 0.23 if y < 2.0 else 0.29,
        })
    parts.append(build_sculpted_section(
        "FrontClip", front_stations, "CarPaint", mirror_x=True,
        subsurf=2, close_front=True, close_rear=True
    ))

    # ---- 2. Rear clip (Y = -2.16 rounded tail to -0.58 B-pillar) with C2-smooth shoulder & wheel arch ----
    rear_ys = sorted(set(
        [-2.160, -2.120, -2.040, -1.920, -1.820]
        + arch_station_ys(REAR_Y)
        + [-0.790, -0.680, -0.605, -0.590, -0.580]
    ))
    rear_stations = []
    for y in rear_ys:
        t, taper, flare, x_sh, x_mid_max, x_rock, z_bot_base, z_top, z_hood, z_sh = rear_profile(y)
        x_hood = 0.62 * taper
        z_bot = side_arch_z(y, REAR_Y, base_z=z_bot_base)
        in_arch = abs(y - REAR_Y) < (ARCH_R + ARCH_FILLET_OUT - 0.005)
        base_z_mid = 0.545 + 0.045 * t
        z_mid = min(z_sh - 0.040, smax(base_z_mid, z_bot + 0.044, k=0.075))
        x_mid_pt = side_barrel_x(x_sh, x_mid_max, x_rock, z_mid, z_bot_base, z_sh)
        x_lip_pt = side_barrel_x(x_sh, x_mid_max, x_rock, z_bot, z_bot_base, z_sh)

        sweep = 0.0
        if y < -1.88:
            u = (-1.88 - y) / (-1.88 - (-2.16))
            sweep = 0.09 * (u ** 1.7)
        if y <= -2.115:
            u = (-2.115 - y) / (-2.115 - (-2.16))
            s_t = 1.0 - 0.14 * (u ** 1.4)
            x_sh *= s_t
            x_mid_pt *= s_t
            x_lip_pt *= s_t
            x_hood *= (1.0 - 0.16 * (u ** 1.4))
            z_top -= 0.042 * (u ** 1.5)
            z_hood -= 0.045 * (u ** 1.5)
            z_sh -= 0.050 * (u ** 1.5)
            z_mid -= 0.030 * (u ** 1.5)
            z_bot += 0.025 * (u ** 1.5)

        dy_arch = abs(y - REAR_Y)
        in_arch = dy_arch < (ARCH_R + ARCH_FILLET_OUT + 0.015)
        r_cav = ARCH_R + 0.058
        z_cav_rad = ARCH_CENTER_Z + math.sqrt(max(0.0, r_cav * r_cav - dy_arch * dy_arch)) if dy_arch < r_cav else z_bot + 0.055
        z_cav = min(z_sh - 0.010, max(z_bot + 0.050, z_cav_rad))
        rear_stations.append({
            "y": y,
            "y_side": y + sweep,
            "x_hood": x_hood,
            "x_shoulder": x_sh,
            "x_mid": x_mid_pt,
            "x_lip": x_lip_pt,
            "z_top": z_top,
            "z_hood": z_hood,
            "z_shoulder": z_sh,
            "z_mid": z_mid,
            "z_bot": z_bot,
            "in_arch": in_arch,
            "z_cav": z_cav,
            "x_inner": 0.36 if in_arch else max(0.24, x_mid_pt - 0.22),
            "z_under": 0.23 if y > -1.95 else 0.31,
        })
    parts.append(build_sculpted_section(
        "RearClip", rear_stations, "CarPaint", mirror_x=True,
        subsurf=2, close_front=True, close_rear=True
    ))

    # ---- 3. Flush Rocker Sills, Floorpan & Recessed Door-Jamb Shutline Backing ----
    bm = bmesh.new()
    # Structural underbody floorpan (strictly between FrontClip and RearClip — zero overlap!)
    bm_add_box(bm, -0.76, 0.76, -0.575, 0.615, 0.205, 0.242, mat_idx=0)
    # Outer painted rocker sills: match FrontClip/RearClip bottom exactly (Z=0.210..0.242, X<=0.850)
    # and terminate cleanly at Y=-0.578..+0.618 so zero coplanar z-fighting with clips!
    for sx in (-1.0, 1.0):
        x0, x1 = sorted((sx * 0.74, sx * 0.848))
        bm_add_box(bm, x0, x1, -0.578, 0.618, 0.210, 0.244, mat_idx=1)
    sills = create_mesh_object("Sills", bm, ["CarTrim", "CarPaint"])
    apply_modifiers_and_transforms(sills, bevel_width=0.006, bevel_segments=2, subsurf_levels=0)
    parts.append(sills)

    # Recessed satin-dark front & rear door-jamb backing strips: follow the curved barrel
    # profile with >=12 mm inset at every height and taper cleanly below the upper shoulder
    # (Z <= 0.822) so nothing ever protrudes past the front/rear door shutlines.
    bm_jamb = bmesh.new()
    jamb_profile = [
        # (z,     x_in,  x_out)
        (0.244, 0.742, 0.800),
        (0.320, 0.742, 0.818),
        (0.450, 0.742, 0.828),
        (0.580, 0.742, 0.824),
        (0.680, 0.742, 0.808),
        (0.750, 0.742, 0.790),
        (0.795, 0.742, 0.770),
        (0.822, 0.742, 0.756),
    ]
    for sx in (-1.0, 1.0):
        for y0, y1 in ((0.590, 0.618), (-0.578, -0.552)):
            jgrid = []
            for z_j, x_in, x_out in jamb_profile:
                jx0, jx1 = sorted((sx * x_in, sx * x_out))
                jgrid.append([
                    Vector((jx0, y0, z_j)),
                    Vector((jx1, y0, z_j)),
                    Vector((jx1, y1, z_j)),
                    Vector((jx0, y1, z_j)),
                ])
            bm_loft_closed_grid(bm_jamb, jgrid, mat_idx=0, cap_start=True, cap_end=True)
    jambs = create_mesh_object("DoorJambs", bm_jamb, ["CarTrim"])
    apply_modifiers_and_transforms(jambs, bevel_width=0.003, bevel_segments=1, subsurf_levels=0)
    parts.append(jambs)

    # ---- 4. Smooth recessed semicircular wheel-well liners (zero overlap, closed lower corners) ----
    def front_outer_x(y, z):
        _, _, _, x_sh, x_mid, x_rock, z_bb, _, _, z_sh = front_profile(y)
        return side_barrel_x(x_sh, x_mid, x_rock, z, z_bb, z_sh)

    def rear_outer_x(y, z):
        _, _, _, x_sh, x_mid, x_rock, z_bb, _, _, z_sh = rear_profile(y)
        return side_barrel_x(x_sh, x_mid, x_rock, z, z_bb, z_sh)

    for sx in (-1.0, 1.0):
        parts.append(build_wheel_drum(
            FRONT_Y, sx,
            outer_x_fn=front_outer_x,
            base_z_fn=lambda y: front_profile(y)[6],
        ))
        parts.append(build_wheel_drum(
            REAR_Y, sx,
            outer_x_fn=rear_outer_x,
            base_z_fn=lambda y: rear_profile(y)[6],
        ))

    # ---- 5. Sculpted Roof Panel (exact shared header & rail curves, zero rear overhang/gap) ----
    roof_ys = [
        ROOF_Y_REAR,
        ROOF_Y_REAR + 0.015,
        ROOF_Y_REAR + 0.055,
        -0.78, -0.57, -0.30, 0.00,
        ROOF_Y_FRONT - 0.055,
        ROOF_Y_FRONT - 0.015,
        ROOF_Y_FRONT,
    ]
    roof_grid = []
    for y in roof_ys:
        zc = roof_center_z(y)
        ze = roof_rail_z(y)
        we = roof_rail_x(y)
        # Smooth planform curve matching front & rear glass headers
        t_roof = (y - ROOF_Y_REAR) / (ROOF_Y_FRONT - ROOF_Y_REAR)  # 0 at rear, 1 at front
        # Blend planform curve cleanly from rear header (+0.024*u^2) to front header (-0.024*u^2)
        curve_k = 0.024 * (1.0 - 2.0 * t_roof)

        def y_at(u):
            return y + curve_k * (u * u)

        row = [
            Vector((0.0,       y_at(0.0),  zc)),
            Vector((we * 0.38, y_at(0.38), zc - 0.005)),
            Vector((we * 0.74, y_at(0.74), zc - 0.017)),
            Vector((we,        y_at(1.0),  ze)),
            Vector((we - 0.016, y_at(1.0), ze - 0.016)),
            Vector((we - 0.030, y_at(0.95), ze - ROOF_THICK)),
            Vector((we * 0.55, y_at(0.55), zc - ROOF_THICK - 0.004)),
            Vector((0.0,       y_at(0.0),  zc - ROOF_THICK)),
        ]
        roof_grid.append(row)

    bm = bmesh.new()
    vrows = bm_loft_grid(bm, roof_grid, mat_idx=0)
    for end_row, rev in ((vrows[0], True), (vrows[-1], False)):
        quads = [
            (end_row[0], end_row[1], end_row[6], end_row[7]),
            (end_row[1], end_row[2], end_row[5], end_row[6]),
            (end_row[2], end_row[3], end_row[4], end_row[5]),
        ]
        for q in quads:
            pts = list(reversed(q)) if rev else list(q)
            try:
                bm.faces.new(pts)
            except ValueError:
                pass
    roof = create_mesh_object("Roof", bm, ["CarPaint"])
    apply_modifiers_and_transforms(roof, bevel_width=0.0, subsurf_levels=2, mirror_x=True)
    parts.append(roof)

    # ---- 6. Flush-blended A-, B-, and C-Pillars + Quarter-Window Frame Trim ----
    def add_curved_pillar(pt_fn, sx, w_x_bot, w_x_top, d_y_bot, d_y_top, mat_name="CarPaint",
                          v_start=-0.05, v_end=1.04, n_steps=13):
        """Lofts a closed-ring pillar along the exact shared parametric curve pt_fn(sx, v).
        Slightly extends past v=0 and v=1 so both ends embed cleanly into body & roof."""
        bm_p = bmesh.new()
        grid = []
        for i in range(n_steps):
            frac = i / (n_steps - 1)
            v = v_start + (v_end - v_start) * frac
            u = max(0.0, min(1.0, v))
            c = pt_fn(sx, v)
            dy = d_y_bot * (1.0 - u) + d_y_top * u
            wx = w_x_bot * (1.0 - u) + w_x_top * u
            # 8-point rounded octagonal cross-section (closed ring, zero seam duplicates!)
            ring = [
                Vector((c.x - wx,        c.y - dy * 0.65, c.z)),
                Vector((c.x - wx * 0.65, c.y - dy,        c.z)),
                Vector((c.x + wx * 0.65, c.y - dy,        c.z)),
                Vector((c.x + wx,        c.y - dy * 0.65, c.z)),
                Vector((c.x + wx,        c.y + dy * 0.65, c.z)),
                Vector((c.x + wx * 0.65, c.y + dy,        c.z)),
                Vector((c.x - wx * 0.65, c.y + dy,        c.z)),
                Vector((c.x - wx,        c.y + dy * 0.65, c.z)),
            ]
            grid.append(ring)
        bm_loft_closed_grid(bm_p, grid, mat_idx=0, cap_start=True, cap_end=True)
        o = create_mesh_object("Pillar", bm_p, [mat_name])
        apply_modifiers_and_transforms(o, bevel_width=0.0, subsurf_levels=1)
        return o

    for sx in (-1.0, 1.0):
        # A-pillar (painted, plunges smoothly into cowl with zero floating tip or fender pinprick)
        parts.append(add_curved_pillar(
            a_pillar_pt, sx, w_x_bot=0.023, w_x_top=0.022, d_y_bot=0.038, d_y_top=0.032,
            mat_name="CarPaint", v_start=-0.08, v_end=1.02
        ))
        # B-pillar (satin black trim, plunges flush into rear quarter shoulder with zero stub)
        parts.append(add_curved_pillar(
            b_pillar_pt, sx, w_x_bot=0.021, w_x_top=0.020, d_y_bot=0.034, d_y_top=0.030,
            mat_name="CarTrim", v_start=-0.08, v_end=1.02
        ))
        # C-pillar / fastback sail panel (painted, smoothly widening into rear deck with zero overhanging nub)
        parts.append(add_curved_pillar(
            c_pillar_pt, sx, w_x_bot=0.028, w_x_top=0.024, d_y_bot=0.064, d_y_top=0.040,
            mat_name="CarPaint", v_start=-0.02, v_end=1.02
        ))

        # Sleek recessed satin-black quarter-window weatherstrip channels (flush, never bulging!)
        bm_f = bmesh.new()
        n_m = 11
        # Lower beltline weatherstrip tucked flush into rear quarter shoulder
        belt_grid = []
        p_b0 = b_pillar_pt(sx, 0.02)
        p_c0 = c_pillar_pt(sx, 0.02)
        for i in range(n_m):
            u = i / (n_m - 1)
            y_m = p_b0.y * (1.0 - u) + p_c0.y * u
            _, _, _, _, _, _, _, _, _, z_sh_r = rear_profile(y_m)
            x_m = sx * (abs(p_b0.x) * (1.0 - u) + abs(p_c0.x) * u)
            z_m = z_sh_r - 0.002
            wx, wz = 0.009, 0.009
            ring = [
                Vector((x_m - wx, y_m, z_m - wz)),
                Vector((x_m + wx, y_m, z_m - wz)),
                Vector((x_m + wx, y_m, z_m + wz)),
                Vector((x_m - wx, y_m, z_m + wz)),
            ]
            belt_grid.append(ring)
        bm_loft_closed_grid(bm_f, belt_grid, mat_idx=0, cap_start=True, cap_end=True)

        # Upper roof-rail weatherstrip channel recessed cleanly UNDER painted roof rail (no z-fighting!)
        rail_grid = []
        p_b1 = b_pillar_pt(sx, 0.98)
        p_c1 = c_pillar_pt(sx, 0.98)
        for i in range(n_m):
            u = i / (n_m - 1)
            y_m = p_b1.y * (1.0 - u) + p_c1.y * u
            x_m = sx * (roof_rail_x(y_m) - 0.020)
            z_m = roof_rail_z(y_m) - 0.024
            wx, wz = 0.008, 0.008
            ring = [
                Vector((x_m - wx, y_m, z_m - wz)),
                Vector((x_m + wx, y_m, z_m - wz)),
                Vector((x_m + wx, y_m, z_m + wz)),
                Vector((x_m - wx, y_m, z_m + wz)),
            ]
            rail_grid.append(ring)
        bm_loft_closed_grid(bm_f, rail_grid, mat_idx=0, cap_start=True, cap_end=True)

        qw_trim = create_mesh_object(f"QuarterTrim_{'L' if sx < 0 else 'R'}", bm_f, ["CarTrim"])
        apply_modifiers_and_transforms(qw_trim, bevel_width=0.0, subsurf_levels=0)
        parts.append(qw_trim)

    # ---- 7. Analytical Single-Sheet Curved Glass (Zero Subsurf Shrinkage, Zero Corner Kinks) ----
    # CarGlass has _DoubleSidedEnable = 1 in Unity HDRP and is double-sided in Cycles, so a dense
    # smooth analytical single sheet tucked 12-18 mm into every surrounding frame eliminates both
    # subsurf corner-rounding gaps AND bright solidified perimeter rim outlines.
    def build_curved_glass(name, rows_pts):
        bm_g = bmesh.new()
        bm_loft_grid(bm_g, rows_pts, mat_idx=0)
        o = create_mesh_object(name, bm_g, ["CarGlass"])
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.select_all(action='DESELECT')
        o.select_set(True)
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
        set_smooth_shading(o)
        return o

    # 7a. Front Windshield (tucked cleanly inside Roof front header, A-pillars, and FrontClip cowl)
    ws_rows = []
    n_v, n_u = 15, 17
    for iv in range(n_v):
        # Strictly within [0, 1] vertically so top sits dead-center inside roof header thickness
        v = iv / (n_v - 1)
        ap = a_pillar_pt(1.0, v)
        w = ap.x  # dead center of A-pillar cross-section
        y_crown = 0.032 * (1.0 - v) + 0.024 * v
        z_crown = 0.030
        # Tuck top edge 16 mm back inside roof front header, bottom edge 16 mm down/forward inside cowl
        row = []
        for iu in range(n_u):
            u = -1.0 + 2.0 * iu / (n_u - 1)
            mid_factor = 1.0 - u * u
            y_tuck = (0.010 * ((1.0 - v) ** 2) - 0.016 * (v ** 2)) * (0.30 + 0.70 * mid_factor)
            z_tuck = (-0.014 * ((1.0 - v) ** 2) - 0.004 * (v ** 2)) * mid_factor
            x = u * w
            y = ap.y + y_crown * mid_factor + y_tuck
            z = ap.z + z_crown * mid_factor + z_tuck
            row.append(Vector((x, y, z)))
        ws_rows.append(row)
    parts.append(build_curved_glass("Windshield", ws_rows))

    # 7b. Rear Fastback Windshield (tucked cleanly inside Roof trailing edge, C-pillars, and RearClip deck)
    rw_rows = []
    for iv in range(n_v):
        # Strictly within [0, 1] so top sits dead-center inside roof trailing header, never protruding!
        v = iv / (n_v - 1)
        cp = c_pillar_pt(1.0, v)
        w = cp.x  # follows C-pillar centerline identically — zero corner kink!
        # Match Roof trailing edge planform EXACTLY: center is 24 mm MORE REARWARD than corners!
        y_crown = -0.024
        z_crown = 0.030
        row = []
        for iu in range(n_u):
            u = -1.0 + 2.0 * iu / (n_u - 1)
            mid_factor = 1.0 - u * u
            # Keep left/right edges (u=±1) dead-center on C-pillar centerline; tuck center into roof & deck
            y_tuck = (0.016 * (v ** 2) - 0.010 * ((1.0 - v) ** 2)) * (0.35 + 0.65 * mid_factor)
            z_tuck = (-0.012 * ((1.0 - v) ** 2) - 0.004 * (v ** 2)) * mid_factor
            x = u * w
            y = cp.y + y_crown * mid_factor + y_tuck
            z = cp.z + z_crown * mid_factor + z_tuck
            row.append(Vector((x, y, z)))
        rw_rows.append(row)
    parts.append(build_curved_glass("RearWindow", rw_rows))

    # 7c. Rear Side Quarter Windows (all 4 edges tucked cleanly into B-pillar, C-pillar, Roof rail, Beltline)
    for sx in (-1.0, 1.0):
        qw_rows = []
        nq_v, nq_u = 13, 13
        for iv in range(nq_v):
            v = iv / (nq_v - 1)
            pb = b_pillar_pt(sx, v)
            pc = c_pillar_pt(sx, v)
            # Tuck 8 mm into B-pillar (forward) and 10 mm into C-pillar (rearward)
            y_front = pb.y + 0.008
            y_rear = pc.y - 0.010
            row = []
            for iu in range(nq_u):
                u = iu / (nq_u - 1)
                y = y_front * (1.0 - u) + y_rear * u
                y_r = max(ROOF_Y_REAR, min(ROOF_Y_FRONT, y))
                # Dead center inside recessed roof rail weatherstrip channel
                x_top = sx * (roof_rail_x(y_r) - 0.020)
                z_top = roof_rail_z(y_r) - 0.022
                # Dead center inside RearClip upper shoulder & slim beltline weatherstrip
                _, _, _, _, _, _, _, _, _, z_sh_r = rear_profile(y)
                z_bot_target = z_sh_r - 0.003

                x_p = pb.x * (1.0 - u) + pc.x * u
                x_rail_delta = x_top - (b_pillar_pt(sx, 1.0).x * (1.0 - u) + c_pillar_pt(sx, 1.0).x * u)
                x = x_p + x_rail_delta * (v ** 1.5)

                z_p = pb.z * (1.0 - u) + pc.z * u
                z_rail_delta = z_top - (b_pillar_pt(sx, 1.0).z * (1.0 - u) + c_pillar_pt(sx, 1.0).z * u)
                z_belt_delta = z_bot_target - (b_pillar_pt(sx, 0.0).z * (1.0 - u) + c_pillar_pt(sx, 0.0).z * u)
                z = z_p + z_rail_delta * (v ** 1.5) + z_belt_delta * ((1.0 - v) ** 1.5)
                row.append(Vector((x, y, z)))
            if sx < 0:
                row.reverse()
            qw_rows.append(row)
        parts.append(build_curved_glass(f"QuarterGlass_{'L' if sx < 0 else 'R'}", qw_rows))

    # ---- 8. Exterior Trim: Grille, Swept Headlights, Taillights, Diffuser, Exhausts ----
    bm = bmesh.new()
    # Material slots: 0=CarTrim, 1=CarChrome, 2=CarHeadlight, 3=CarTaillight
    # Front upper grille surround & chrome accent bar (flush on curved nose)
    bm_add_box(bm, -0.37, 0.37, 2.08, 2.182, 0.43, 0.545, mat_idx=0)
    bm_add_box(bm, -0.35, 0.35, 2.16, 2.192, 0.485, 0.508, mat_idx=1)
    # Front lower splitter lip (clean chin spoiler)
    bm_add_box(bm, -0.60, 0.60, 1.98, 2.165, 0.255, 0.295, mat_idx=0)
    # Front license plate
    bm_add_box(bm, -0.20, 0.20, 2.15, 2.188, 0.325, 0.405, mat_idx=0)

    # Swept sculpted headlights flush along the rounded nose corners
    for sx in (-1.0, 1.0):
        hl_rot = Matrix.Rotation(math.radians(-sx * 24.0), 4, 'Z') @ Matrix.Rotation(math.radians(-10.0), 4, 'X')
        h_mat = Matrix.Translation((sx * 0.54, 2.060, 0.560)) @ hl_rot @ Matrix.Diagonal((0.33, 0.11, 0.082, 1.0))
        res = bmesh.ops.create_cube(bm, size=1.0, matrix=h_mat)
        for v in res["verts"]:
            for f in v.link_faces:
                f.material_index = 0
        l_mat = Matrix.Translation((sx * 0.545, 2.082, 0.564)) @ hl_rot @ Matrix.Diagonal((0.30, 0.085, 0.060, 1.0))
        res = bmesh.ops.create_cube(bm, size=1.0, matrix=l_mat)
        for v in res["verts"]:
            for f in v.link_faces:
                f.material_index = 2

    # Sculpted rear LED taillights + dark housing (flush on rear corners)
    bm_add_box(bm, -0.64, 0.64, -2.126, -2.03, 0.68, 0.755, mat_idx=3)
    bm_add_box(bm, -0.66, 0.66, -2.116, -2.02, 0.665, 0.770, mat_idx=0)

    # Rear diffuser + dual chrome exhaust tips
    bm_add_box(bm, -0.60, 0.60, -2.095, -1.94, 0.28, 0.375, mat_idx=0)
    for sx in (-1.0, 1.0):
        bm_add_cylinder(bm, Vector((sx * 0.44, -2.085, 0.320)), 0.040, 0.12, segments=16, axis='Y', mat_idx=1)

    # Rear license plate (proud of rear bumper center)
    bm_add_box(bm, -0.22, 0.22, -2.155, -2.10, 0.46, 0.56, mat_idx=1)

    trim_obj = create_mesh_object("ExteriorTrim", bm, ["CarTrim", "CarChrome", "CarHeadlight", "CarTaillight"])
    apply_modifiers_and_transforms(trim_obj, bevel_width=0.008, bevel_segments=2, subsurf_levels=0)
    parts.append(trim_obj)

    body = parts[0]
    body.name = "Body"
    join_objects(body, parts[1:])
    add_box_uvs(body)
    return body


# ---------------------------------------------------------------- doors (origin at hinge)

def build_door(is_left):
    """Builds Door_L or Door_R with origin accurately placed at the front hinge."""
    sx = -1.0 if is_left else 1.0
    name = "Door_L" if is_left else "Door_R"
    hinge = Vector((sx * HINGE_X, HINGE_Y, HINGE_Z))

    parts = []

    # ---- 1. Sculpted outer door skin matching FrontClip/RearClip barrel profile exactly ----
    bm = bmesh.new()
    ys = [DOOR_Y0 + 0.003, DOOR_Y0 + 0.018, -0.32, 0.0, 0.32, DOOR_Y1 - 0.018, DOOR_Y1 - 0.003]
    z_top_d, z_mid_d, z_bot_d = 0.876, 0.545, 0.244
    x_top_d = side_barrel_x(0.818, 0.885, 0.850, z_top_d, 0.210, 0.876)
    x_mid_d = side_barrel_x(0.818, 0.885, 0.850, z_mid_d, 0.210, 0.876)
    x_bot_d = side_barrel_x(0.818, 0.885, 0.850, z_bot_d, 0.210, 0.876)
    grid = []
    for y in ys:
        # 6-point closed cross-section (NO duplicate seam vertex -> 100% manifold & L/R symmetric!)
        row = [
            Vector((sx * x_top_d, y, z_top_d)),
            Vector((sx * x_mid_d, y, z_mid_d)),
            Vector((sx * x_bot_d, y, z_bot_d)),
            Vector((sx * 0.775,   y, 0.252)),
            Vector((sx * 0.768,   y, 0.545)),
            Vector((sx * 0.778,   y, 0.862)),
        ]
        if is_left:
            row.reverse()
        grid.append(row)

    bm_loft_closed_grid(bm, grid, mat_idx=0, cap_start=True, cap_end=True)

    skin = create_mesh_object(f"{name}_Skin", bm, ["CarPaint"])
    apply_modifiers_and_transforms(skin, bevel_width=0.0, subsurf_levels=2)
    parts.append(skin)

    # ---- 2. Interior door panel & padded armrest ----
    bm = bmesh.new()
    x0, x1 = sorted((sx * 0.735, sx * 0.774))
    bm_add_box(bm, x0, x1, DOOR_Y0 + 0.045, DOOR_Y1 - 0.045, 0.30, 0.835, mat_idx=0)
    ax0, ax1 = sorted((sx * 0.695, sx * 0.755))
    bm_add_box(bm, ax0, ax1, -0.32, 0.36, 0.56, 0.62, mat_idx=1)
    card = create_mesh_object(f"{name}_Card", bm, ["CarInterior", "CarLeather"])
    apply_modifiers_and_transforms(card, bevel_width=0.009, bevel_segments=2, subsurf_levels=0)
    parts.append(card)

    # ---- 3. Analytical single-sheet curved door window glass (flush with A/B pillars & roof rail) ----
    bm = bmesh.new()
    win_rows = []
    n_dv, n_du = 13, 13
    for iv in range(n_dv):
        # Strictly within [0, 1] vertically so top tucks dead-center into roof rail channel
        v = iv / (n_dv - 1)
        pa = a_pillar_pt(sx, v)
        pb = b_pillar_pt(sx, v)
        # Keep door glass cleanly inside A-pillar & B-pillar edges (slight tuck at closed pose)
        y_front = min(DOOR_Y1 - 0.006, pa.y + 0.008)
        y_rear = pb.y - 0.006
        row = []
        for iu in range(n_du):
            u = iu / (n_du - 1)
            y = y_rear * (1.0 - u) + y_front * u
            y_r = max(ROOF_Y_REAR, min(ROOF_Y_FRONT, y))
            x_top = sx * (roof_rail_x(y_r) - 0.018)
            z_top = roof_rail_z(y_r) - 0.018

            x_p = pb.x * (1.0 - u) + pa.x * u
            x_rail_delta = x_top - (b_pillar_pt(sx, 1.0).x * (1.0 - u) + a_pillar_pt(sx, 1.0).x * u)
            # Tuck bottom edge dead-center inside door skin slot (|X| = 0.798 inside [0.778, 0.818])
            x_bot_delta = (sx * 0.798) - (b_pillar_pt(sx, 0.0).x * (1.0 - u) + a_pillar_pt(sx, 0.0).x * u)
            x = x_p + x_rail_delta * (v ** 1.5) + x_bot_delta * ((1.0 - v) ** 1.5)

            z_p = pb.z * (1.0 - u) + pa.z * u
            z_rail_delta = z_top - (b_pillar_pt(sx, 1.0).z * (1.0 - u) + a_pillar_pt(sx, 1.0).z * u)
            z_belt_delta = 0.840 - (b_pillar_pt(sx, 0.0).z * (1.0 - u) + a_pillar_pt(sx, 0.0).z * u)
            z = z_p + z_rail_delta * (v ** 1.5) + z_belt_delta * ((1.0 - v) ** 1.5)
            row.append(Vector((x, y, z)))
        if is_left:
            row.reverse()
        win_rows.append(row)
    bm_loft_grid(bm, win_rows, mat_idx=0)
    glass = create_mesh_object(f"{name}_Glass", bm, ["CarGlass"])
    bpy.context.view_layer.objects.active = glass
    bpy.ops.object.select_all(action='DESELECT')
    glass.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    set_smooth_shading(glass)
    parts.append(glass)

    # ---- 4. Flush chrome door handle & door-mounted aerodynamic wing mirror ----
    # Door handle + painted mirror housing (embedded solidly onto door skin / stalk)
    bm = bmesh.new()
    # Chrome door handle: inner edge |X|=0.812 seats solidly into curved door skin (outer |X|~0.830)
    hx0, hx1 = sorted((sx * 0.812, sx * 0.864))
    bm_add_box(bm, hx0, hx1, -0.44, -0.27, 0.77, 0.805, mat_idx=0)
    # Painted mirror housing
    mx0, mx1 = sorted((sx * 0.895, sx * 1.055))
    bm_add_box(bm, mx0, mx1, 0.34, 0.468, 0.880, 0.975, mat_idx=1)
    hw = create_mesh_object(f"{name}_Hardware", bm, ["CarChrome", "CarPaint"])
    apply_modifiers_and_transforms(hw, bevel_width=0.012, bevel_segments=2, subsurf_levels=1)
    parts.append(hw)

    # Sculpted satin-black mirror pedestal & swept arm: base embeds cleanly inside the upper
    # outer door skin (|X|=0.796 inside [0.782, 0.825] at Z=0.80..0.84, clear of inner panel & glass)
    # and sweeps smoothly up and outboard into the mirror housing (|X|=0.955, Z=0.918).
    bm_stalk = bmesh.new()
    stalk_stations = [
        # (x_mag, y_c,   z_c,   dy_h,  dz_h)
        (0.796, 0.415, 0.818, 0.046, 0.018),  # deeply rooted inside upper outer door panel
        (0.832, 0.412, 0.826, 0.044, 0.017),  # flush collar emerging from curved door shoulder
        (0.875, 0.405, 0.862, 0.032, 0.015),  # tapered aerodynamic swept arm
        (0.915, 0.400, 0.896, 0.034, 0.016),  # meets inboard/lower mirror cap
        (0.955, 0.400, 0.918, 0.034, 0.018),  # rooted solidly inside mirror cap
    ]
    stalk_grid = []
    n_ring = 8
    for x_mag, y_c, z_c, dy_h, dz_h in stalk_stations:
        ring = []
        for k in range(n_ring):
            ang = 2.0 * math.pi * k / n_ring
            ring.append(Vector((sx * x_mag, y_c + dy_h * math.cos(ang), z_c + dz_h * math.sin(ang))))
        if is_left:
            ring.reverse()
        stalk_grid.append(ring)
    bm_loft_closed_grid(bm_stalk, stalk_grid, mat_idx=0, cap_start=True, cap_end=True)
    stalk = create_mesh_object(f"{name}_MirrorStalk", bm_stalk, ["CarTrim"])
    apply_modifiers_and_transforms(stalk, bevel_width=0.0, subsurf_levels=1)
    parts.append(stalk)

    door = parts[0]
    door.name = name
    join_objects(door, parts[1:])

    for v in door.data.vertices:
        v.co -= hinge
    door.data.update()
    door.location = hinge
    door.rotation_euler = (0.0, 0.0, 0.0)
    door.scale = (1.0, 1.0, 1.0)
    add_box_uvs(door)
    return door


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
    bm_add_box(bm, -0.72, 0.72, -0.84, 0.62, 0.24, 0.265, mat_idx=0)
    # Narrow rear footwell/trunk floor between rear wheel-well bulkheads (|X| <= 0.43)
    bm_add_box(bm, -0.43, 0.43, -1.12, -0.82, 0.24, 0.265, mat_idx=0)
    # Center console & padded armrest
    bm_add_box(bm, -0.13, 0.13, -0.45, 0.52, 0.25, 0.50, mat_idx=0)
    bm_add_box(bm, -0.12, 0.12, -0.38, 0.04, 0.50, 0.555, mat_idx=1)
    bm_add_cylinder(bm, Vector((0.0, 0.22, 0.56)), 0.012, 0.12, segments=12, axis='Z', mat_idx=3)
    bm_add_cylinder(bm, Vector((0.0, 0.22, 0.63)), 0.024, 0.045, segments=14, axis='Z', mat_idx=1)
    # Front firewall (strictly behind cowl Y<=0.62 and below hood Z<=0.82)
    bm_add_box(bm, -0.74, 0.74, 0.58, 0.63, 0.25, 0.81, mat_idx=0)
    # Rear bulkhead (strictly between wheel wells |X|<=0.43)
    bm_add_box(bm, -0.43, 0.43, -1.16, -1.06, 0.25, 0.88, mat_idx=0)
    # Rear parcel shelf strictly inside RearWindow footprint (never pokes through exterior rear deck!)
    bm_add_box(bm, -0.58, 0.58, -1.56, -0.98, 0.85, 0.885, mat_idx=0)
    for sx in (-1.0, 1.0):
        # Forward lower quarter panel ahead of rear wheel well (Y=-0.84..-0.60)
        qx0, qx1 = sorted((sx * 0.68, sx * 0.74))
        bm_add_box(bm, qx0, qx1, -0.84, -0.60, 0.26, 0.80, mat_idx=0)
    # Foot pedals
    bm_add_box(bm, -0.46, -0.37, 0.54, 0.58, 0.33, 0.42, mat_idx=3)
    bm_add_box(bm, -0.31, -0.25, 0.55, 0.59, 0.30, 0.43, mat_idx=3)
    # Rearview mirror
    bm_add_box(bm, -0.014, 0.014, 0.29, 0.33, 1.24, 1.31, mat_idx=2)
    bm_add_box(bm, -0.105, 0.105, 0.28, 0.315, 1.20, 1.255, mat_idx=2)

    base = create_mesh_object("Interior_Base", bm, ["CarInterior", "CarLeather", "CarTrim", "CarChrome", "CarGlass"])
    apply_modifiers_and_transforms(base, bevel_width=0.008, bevel_segments=2, subsurf_levels=0)
    parts.append(base)

    # ---- 2. Sculpted Smooth Dashboard + Instrument Binnacle + Infotainment (strictly inside cowl!) ----
    bm = bmesh.new()
    bm_add_box(bm, -0.73, 0.73, 0.38, 0.63, 0.64, 0.835, mat_idx=0)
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
    parts.append(sw_obj)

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
        Matrix.Translation((0.0, -0.76, 0.37)) @ Matrix.Diagonal((0.86, 0.44, 0.14, 1.0)),
        Matrix.Translation((0.0, -0.99, 0.72)) @ Matrix.Rotation(math.radians(16.0), 4, 'X') @ Matrix.Diagonal((0.86, 0.13, 0.54, 1.0)),
    ]:
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0, matrix=mat_xform)
        rb = create_mesh_object("RearBench", bm, ["CarLeather"])
        apply_modifiers_and_transforms(rb, bevel_width=0.032, bevel_segments=2, subsurf_levels=2)
        parts.append(rb)

    interior = parts[0]
    interior.name = "Interior"
    join_objects(interior, parts[1:])
    add_box_uvs(interior)
    return interior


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
        ("preview_door_open.png", (-2.6, -1.6, 1.45), (-0.15, 0.15, 0.72), 34.0, True),
        ("preview_interior.png",  int_loc, (int_loc[0] + 0.05, int_loc[1] + 2.5, int_loc[2] - 0.18), 24.0, False),
    ]

    door_l = bpy.data.objects.get("Door_L")
    for filename, loc, target, lens, open_door in shots:
        if door_l:
            door_l.rotation_euler = (0.0, 0.0, math.radians(-62.0) if open_door else 0.0)
        point_cam(loc, target, lens)
        out_path = os.path.join(out_dir, filename)
        scene.render.filepath = out_path
        bpy.ops.render.render(write_still=True)
        print(f"Rendered ({engine}): {out_path}")

    if door_l:
        door_l.rotation_euler = (0.0, 0.0, 0.0)


# ---------------------------------------------------------------- main

def build_car():
    init_scene()

    body = build_body()
    door_l = build_door(is_left=True)
    door_r = build_door(is_left=False)

    wheel_fl = build_wheel("Wheel_FL", (-WHEEL_X, FRONT_Y, WHEEL_R), is_left=True)
    wheel_fr = build_wheel("Wheel_FR", (WHEEL_X,  FRONT_Y, WHEEL_R), is_left=False)
    wheel_rl = build_wheel("Wheel_RL", (-WHEEL_X, REAR_Y,  WHEEL_R), is_left=True)
    wheel_rr = build_wheel("Wheel_RR", (WHEEL_X,  REAR_Y,  WHEEL_R), is_left=False)

    interior = build_interior()

    add_empty("DriverSeat", (-0.38, -0.05, 0.43))
    add_empty("ExitPoint", (-1.58, -0.05, 0.05))
    add_empty("CameraInterior", (-0.38, -0.08, 1.12))

    bpy.context.view_layer.update()
    all_meshes = [body, door_l, door_r, wheel_fl, wheel_fr, wheel_rl, wheel_rr, interior]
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
