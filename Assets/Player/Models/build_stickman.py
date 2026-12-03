"""Builds Short Drive's stick figure in Blender and exports Assets/Player/Models/StickFigure.fbx.

A skinned, rigged person made of capsules and spheres (one mesh, one material, about 2,200 triangles), with these
animation clips baked into the FBX: Idle, Walk, Run, Wave, Sit, SitDrive.

Run headless:
    blender -b --factory-startup -P Assets/Player/Models/build_stickman.py
Optional preview renders (a contact sheet of poses):
    blender -b --factory-startup -P Assets/Player/Models/build_stickman.py -- --render /path/to/preview_dir

Conventions (the same as the car's):
- 1 unit = 1 metre. The feet stand on Z = 0 and the head's centre is 1.63 m up, level with the first-person eye
  (PersonBody.HeadHeight is 1.62).
- Blender -Y = the way the figure faces (Blender's own "front") -> Unity +Z. The FBX export's axis options don't change
  how Unity reads it, so the figure is simply built facing -Y.
- Blender -X = the figure's right      -> Unity +X.
(The code below is written for a figure facing +Y with its left at -X, which is easier to read, and `flip` turns every
point and pose half a turn about the vertical axis on its way into Blender.)
- Walk and Run are in place (no root motion): move the object, and play the clip by speed.
- Bones: Root > Hips > (Spine > (Head, UpperArm.L > LowerArm.L, UpperArm.R > LowerArm.R), Thigh.L > Shin.L > Foot.L,
  Thigh.R > Shin.R > Foot.R). Hips carries the up-and-down bob. Sit and SitDrive lower the Hips to seat height
  (0.50 m), so put the object where the seat's surface is and the figure rests on it.
- Every clip loops cleanly (the last frame is the first). Sit and SitDrive are the same pose on both of their frames.
"""
import argparse
import math
import os
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
DEFAULT_FBX = os.path.join(SCRIPT_DIR, "StickFigure.fbx")

FPS = 24

# ---------------------------------------------------------------- dimensions (metres)
LIMB_R = 0.034          # arms and legs
TORSO_R = 0.042
HEAD_R = 0.12

HIP_Z = 0.95            # standing
SHOULDER_Z = 1.43
SHOULDER_X = 0.20
NECK_Z = 1.45
HEAD_Z = 1.63
LEG_X = 0.10
KNEE_Z = 0.50
ANKLE_Z = LIMB_R        # so the sole just touches the ground
TOE_Y = 0.15
ELBOW_Z = 1.13
HAND_Z = 0.85

THIGH_LEN = HIP_Z - KNEE_Z
SHIN_LEN = KNEE_Z - ANKLE_Z

def flip(v):
    """A point or direction in the readable frame (facing +Y) as Blender stores it (facing -Y)."""
    return Vector((-v[0], -v[1], v[2]))


MATERIAL = ("StickFigure", (0.035, 0.035, 0.04, 1.0), 0.0, 0.75)


# ---------------------------------------------------------------- mesh

def init_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0
    scene.render.fps = FPS


class Parts:
    """Collects the pieces into one bmesh, each piece weighted fully to one bone."""

    def __init__(self):
        self.bm = bmesh.new()
        self.weights = {}                   # bone name -> [vertex index]
        self.deform = self.bm.verts.layers.deform.verify()

    def _tag(self, bone, verts):
        for v in verts:
            v[self.deform][self.group(bone)] = 1.0

    def group(self, bone):
        return self.weights.setdefault(bone, len(self.weights))

    def sphere(self, bone, centre, radius, segments=10, rings=7, scale=(1, 1, 1)):
        m = Matrix.Translation(flip(centre)) @ Matrix.Diagonal((*scale, 1.0))
        ret = bmesh.ops.create_uvsphere(self.bm, u_segments=segments, v_segments=rings, radius=radius, matrix=m)
        self._tag(bone, ret["verts"])

    def capsule(self, bone, a, b, radius, sides=8):
        """A tube from a to b with a ball at each end, so a bent joint stays round."""
        a, b = flip(a), flip(b)
        axis = b - a
        m = (Matrix.Translation((a + b) / 2) @ axis.to_track_quat('Z', 'Y').to_matrix().to_4x4())
        ret = bmesh.ops.create_cone(self.bm, cap_ends=False, segments=sides, radius1=radius, radius2=radius,
                                    depth=axis.length, matrix=m)
        self._tag(bone, ret["verts"])
        self.sphere(bone, a, radius, sides, 5)
        self.sphere(bone, b, radius, sides, 5)

    def finish(self, name):
        mesh = bpy.data.meshes.new(name)
        self.bm.normal_update()
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = True
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        for bone, index in sorted(self.weights.items(), key=lambda item: item[1]):
            obj.vertex_groups.new(name=bone)
        return obj


def make_material():
    name, colour, metallic, roughness = MATERIAL
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = colour
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    mat.diffuse_color = colour
    return mat


def build_mesh():
    p = Parts()
    # Torso, with a short neck and a bar across the shoulders.
    p.capsule("Spine", (0, 0, HIP_Z), (0, 0, NECK_Z + 0.04), TORSO_R)
    p.capsule("Spine", (-SHOULDER_X, 0, SHOULDER_Z), (SHOULDER_X, 0, SHOULDER_Z), LIMB_R)
    # The head: a ball with a small nose so you can see which way it looks.
    p.sphere("Head", (0, 0, HEAD_Z), HEAD_R, segments=16, rings=10)
    p.sphere("Head", (0, HEAD_R + 0.01, HEAD_Z - 0.01), 0.026, segments=8, rings=5, scale=(1.0, 1.4, 1.0))
    for side, sign in (("L", -1), ("R", 1)):
        x = sign * SHOULDER_X
        p.capsule(f"UpperArm.{side}", (x, 0, SHOULDER_Z), (x, 0, ELBOW_Z), LIMB_R)
        p.capsule(f"LowerArm.{side}", (x, 0, ELBOW_Z), (x, 0, HAND_Z), LIMB_R)
        x = sign * LEG_X
        p.capsule(f"Thigh.{side}", (x, 0, HIP_Z), (x, 0, KNEE_Z), LIMB_R)
        p.capsule(f"Shin.{side}", (x, 0, KNEE_Z), (x, 0, ANKLE_Z), LIMB_R)
        p.capsule(f"Foot.{side}", (x, 0, ANKLE_Z), (x, TOE_Y, ANKLE_Z), LIMB_R)
    # A hip bar joins the two legs.
    p.capsule("Hips", (-LEG_X, 0, HIP_Z), (LEG_X, 0, HIP_Z), LIMB_R)
    obj = p.finish("StickFigure")
    obj.data.materials.append(make_material())
    return obj


# ---------------------------------------------------------------- rig

BONES = [
    # name, parent, head, tail
    ("Root", None, (0, 0, 0), (0, 0, 0.2)),
    ("Hips", "Root", (0, 0, HIP_Z), (0, 0, HIP_Z + 0.1)),
    ("Spine", "Hips", (0, 0, HIP_Z), (0, 0, NECK_Z)),
    ("Head", "Spine", (0, 0, NECK_Z), (0, 0, HEAD_Z + HEAD_R)),
]
for _side, _sign in (("L", -1), ("R", 1)):
    BONES += [
        (f"UpperArm.{_side}", "Spine", (_sign * SHOULDER_X, 0, SHOULDER_Z), (_sign * SHOULDER_X, 0, ELBOW_Z)),
        (f"LowerArm.{_side}", f"UpperArm.{_side}", (_sign * SHOULDER_X, 0, ELBOW_Z), (_sign * SHOULDER_X, 0, HAND_Z)),
        (f"Thigh.{_side}", "Hips", (_sign * LEG_X, 0, HIP_Z), (_sign * LEG_X, 0, KNEE_Z)),
        (f"Shin.{_side}", f"Thigh.{_side}", (_sign * LEG_X, 0, KNEE_Z), (_sign * LEG_X, 0, ANKLE_Z)),
        (f"Foot.{_side}", f"Shin.{_side}", (_sign * LEG_X, 0, ANKLE_Z), (_sign * LEG_X, TOE_Y, ANKLE_Z)),
    ]


def build_rig(mesh_obj):
    data = bpy.data.armatures.new("Armature")
    rig = bpy.data.objects.new("Armature", data)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    for name, parent, head, tail in BONES:
        bone = data.edit_bones.new(name)
        bone.head = flip(head)
        bone.tail = flip(tail)
        if parent:
            bone.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode='OBJECT')
    mesh_obj.parent = rig
    mod = mesh_obj.modifiers.new("Armature", 'ARMATURE')
    mod.object = rig
    return rig


# ---------------------------------------------------------------- poses

class Poser:
    """Poses the rig by rotations about the world's axes, so a pose reads the way it looks:
    X swings a limb forward (+) or back (-), Y swings it out to the left (+) or right (-), Z turns it.
    Each angle is relative to the parent bone, so a knee's angle is the bend, not the shin's tilt."""

    def __init__(self, rig):
        self.rig = rig
        self.rest = {b.name: b.matrix_local.to_3x3() for b in rig.data.bones}
        for pb in rig.pose.bones:
            pb.rotation_mode = 'QUATERNION'

    def reset(self):
        for pb in self.rig.pose.bones:
            pb.rotation_quaternion = (1, 0, 0, 0)
            pb.location = (0, 0, 0)

    def rot(self, bone, x=0.0, y=0.0, z=0.0):
        d = Euler((math.radians(-x), math.radians(-y), math.radians(z)), 'XYZ').to_matrix()
        r = self.rest[bone]
        self.rig.pose.bones[bone].rotation_quaternion = (r.inverted() @ d @ r).to_quaternion()

    def move(self, bone, x=0.0, y=0.0, z=0.0):
        self.rig.pose.bones[bone].location = self.rest[bone].inverted() @ flip((x, y, z))

    def key(self, frame):
        for pb in self.rig.pose.bones:
            pb.keyframe_insert("rotation_quaternion", frame=frame)
            pb.keyframe_insert("location", frame=frame)


def ankle_height(thigh, knee):
    """How high the ankle is above the floor when the hips stay at standing height, for a thigh swung `thigh`
    degrees forward and a knee bent `knee` degrees (both leg-relative, as Poser takes them)."""
    t = math.radians(thigh)
    s = math.radians(thigh - knee)
    return HIP_Z - THIGH_LEN * math.cos(t) - SHIN_LEN * math.cos(s)


def plant(poser, left, right, lift=0.0):
    """Lowers the hips so the lower foot rests on the floor, then adds `lift`."""
    lowest = min(ankle_height(*left), ankle_height(*right))
    poser.move("Hips", z=-(lowest - ANKLE_Z) + lift)


def leg(poser, side, thigh, knee, foot_tilt=0.0):
    """Thigh forward by `thigh`, knee bent back by `knee`, and the foot kept level, plus `foot_tilt` (toe up)."""
    poser.rot(f"Thigh.{side}", x=thigh)
    poser.rot(f"Shin.{side}", x=-knee)
    poser.rot(f"Foot.{side}", x=-(thigh - knee) + foot_tilt)


def arm(poser, side, swing, elbow, out=0.0):
    sign = 1 if side == "L" else -1
    poser.rot(f"UpperArm.{side}", x=swing, y=sign * out)
    poser.rot(f"LowerArm.{side}", x=elbow)


def gait(poser, frames, thigh_amp, knee_amp, arm_amp, elbow, lean, bob, twist, lift_amp=0.0, stance_knee=4.0):
    """One stride loop. Phase 0 is the left leg passing under the body, moving forward."""
    for f in range(frames + 1):
        ph = f / frames * 2 * math.pi
        poser.reset()
        legs = {}
        for side, shift in (("L", 0.0), ("R", math.pi)):
            a = ph + shift
            thigh = thigh_amp * math.sin(a)
            # The knee bends most while the leg swings through, and a little at touchdown.
            knee = stance_knee + knee_amp * max(0.0, math.cos(a + 0.5)) ** 1.5
            leg(poser, side, thigh, knee, foot_tilt=8.0 * max(0.0, math.cos(a)))
            legs[side] = (thigh, knee)
        lift = lift_amp * max(0.0, -math.cos(2 * ph + 0.9)) + bob * math.cos(2 * ph)
        plant(poser, legs["L"], legs["R"], lift)
        # Arms swing against the legs.
        for side, shift in (("L", math.pi), ("R", 0.0)):
            a = ph + shift
            arm(poser, side, arm_amp * math.sin(a), elbow + 0.3 * arm_amp * max(0.0, math.cos(a)))
        poser.rot("Hips", z=twist * math.sin(ph))
        poser.rot("Spine", x=-lean, z=-1.6 * twist * math.sin(ph))
        poser.rot("Head", x=lean * 0.8, z=0.6 * twist * math.sin(ph))
        poser.key(1 + f)


def make_action(rig, name, frames):
    action = bpy.data.actions.new(name)
    rig.animation_data_create()
    rig.animation_data.action = action
    action.use_fake_user = True
    return action


def animate(rig):
    poser = Poser(rig)

    # Idle: two seconds of slow breathing and a little sway.
    make_action(rig, "Idle", 48)
    n = 48
    for f in range(n + 1):
        ph = f / n * 2 * math.pi
        poser.reset()
        breath = math.sin(ph)
        poser.move("Hips", z=0.004 * breath)
        poser.rot("Spine", x=1.2 * breath, z=1.0 * math.sin(ph))
        poser.rot("Head", x=-1.0 * breath, z=-2.0 * math.sin(ph), y=1.0 * math.sin(ph))
        leg(poser, "L", 0, 1.0)
        leg(poser, "R", 0, 1.0)
        arm(poser, "L", 2.0 * math.sin(ph + 0.6), 6 + 2 * breath, out=5.0)
        arm(poser, "R", -2.0 * math.sin(ph + 0.6), 6 + 2 * breath, out=5.0)
        poser.key(1 + f)

    make_action(rig, "Walk", 24)
    gait(poser, 24, thigh_amp=27, knee_amp=38, arm_amp=24, elbow=14, lean=3, bob=0.012, twist=4)

    make_action(rig, "Run", 16)
    gait(poser, 16, thigh_amp=48, knee_amp=95, arm_amp=45, elbow=85, lean=12, bob=0.0, twist=7, lift_amp=0.07,
         stance_knee=14)

    # Wave: the right arm up, the forearm waving, the other arm at the side.
    make_action(rig, "Wave", 48)
    n = 48
    for f in range(n + 1):
        ph = f / n * 2 * math.pi
        poser.reset()
        leg(poser, "L", 0, 1.0)
        leg(poser, "R", 0, 1.0)
        poser.move("Hips", z=0.003 * math.sin(ph * 2))
        poser.rot("Spine", z=-4, x=1)
        poser.rot("Head", z=6.0 * math.sin(ph) + 6, x=-2)
        arm(poser, "L", 2.0 * math.sin(ph + 0.6), 6, out=5.0)
        poser.rot("UpperArm.R", y=-150, x=0)
        poser.rot("LowerArm.R", y=-12 + 32 * math.sin(ph * 4) * -1, x=0)
        poser.key(1 + f)

    # Sit: on a seat with the hands in the lap.
    make_action(rig, "Sit", 2)
    poser.reset()
    sit_legs(poser)
    arm(poser, "L", 14, 78, out=6.0)
    arm(poser, "R", 14, 78, out=6.0)
    poser.key(1)
    poser.key(2)

    # Drive: seated, with both hands up on the wheel.
    make_action(rig, "SitDrive", 2)
    poser.reset()
    sit_legs(poser)
    poser.rot("Spine", x=-4)
    poser.rot("Head", x=4)
    arm(poser, "L", 48, 46, out=4.0)
    arm(poser, "R", 48, 46, out=4.0)
    poser.rot("LowerArm.L", x=46, y=6)
    poser.rot("LowerArm.R", x=46, y=-6)
    poser.key(1)
    poser.key(2)

    # Leave the rig standing in Idle's first frame, since that is the pose the FBX is written in.
    rig.animation_data.action = bpy.data.actions["Idle"]
    bpy.context.scene.frame_set(1)
    bpy.context.view_layer.update()


def sit_legs(poser):
    """Hips at seat height, thighs level, shins down, feet flat."""
    leg(poser, "L", 90, 90)
    leg(poser, "R", 90, 90)
    # Hip joint to the floor: the shin hangs straight down from the knee, so the hips are a shin and an ankle high.
    poser.move("Hips", z=-(HIP_Z - (SHIN_LEN + ANKLE_Z)), y=0.0)
    poser.rot("Spine", x=1)


# ---------------------------------------------------------------- export & preview renders

def export_fbx(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in bpy.data.objects:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={'ARMATURE', 'MESH'},
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z',
        axis_up='Y',
        bake_space_transform=False,
        mesh_smooth_type='FACE',
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        primary_bone_axis='Y',
        secondary_bone_axis='X',
        armature_nodetype='NULL',
        bake_anim=True,
        bake_anim_use_all_actions=True,
        bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0,
        path_mode='STRIP',
    )
    print(f"Exported FBX: {path}")


def render_previews(out_dir, rig):
    """One picture: the standing figure from the front and side, then a strip of walk, run, wave, sit and drive."""
    os.makedirs(out_dir, exist_ok=True)
    scene = bpy.context.scene
    bpy.ops.preferences.addon_enable(module='cycles')
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 520
    scene.render.resolution_y = 640
    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.78, 0.82, 0.88, 1.0)
    bg.inputs[1].default_value = 1.0

    bpy.ops.mesh.primitive_plane_add(size=40.0, location=(0, 0, 0))
    floor = bpy.context.active_object
    fm = bpy.data.materials.new("Floor")
    fm.diffuse_color = (0.75, 0.65, 0.5, 1)
    fm.use_nodes = True
    fm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.75, 0.65, 0.5, 1)
    floor.data.materials.append(fm)

    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN'))
    sun.data.energy = 3.5
    sun.rotation_euler = Euler((math.radians(50), math.radians(10), math.radians(-35)), 'XYZ')
    bpy.context.collection.objects.link(sun)

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = 'ORTHO'

    def shot(name, x_centre, azimuth_deg, ortho=2.0, z=0.9):
        d = 12.0
        a = math.radians(azimuth_deg)
        cam.location = Vector((x_centre + d * math.sin(a), -d * math.cos(a), z + 0.3))
        cam.rotation_euler = (Vector((x_centre, 0, z)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        cam.data.ortho_scale = ortho
        scene.render.filepath = os.path.join(out_dir, name)
        bpy.ops.render.render(write_still=True)
        print("Rendered", name)

    # A row of figures is not possible with one armature, so render the poses one at a time, side-on.
    poses = [("Idle", 1), ("Walk", 1), ("Walk", 7), ("Walk", 13), ("Run", 1), ("Run", 5), ("Run", 9),
             ("Wave", 9), ("Sit", 1), ("SitDrive", 1)]
    for action, frame in poses:
        rig.animation_data.action = bpy.data.actions[action]
        scene.frame_set(frame)
        bpy.context.view_layer.update()
        shot(f"pose_{action}_{frame:02d}_side.png", 0, 90, ortho=1.9, z=0.85)
    for action, frame in (("Idle", 1), ("Wave", 9), ("Walk", 7)):
        rig.animation_data.action = bpy.data.actions[action]
        scene.frame_set(frame)
        bpy.context.view_layer.update()
        shot(f"pose_{action}_{frame:02d}_front.png", 0, 180, ortho=1.9, z=0.85)


# ---------------------------------------------------------------- main

def parse_args():
    argv = sys.argv
    argv = argv[argv.index("--") + 1:] if "--" in argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=DEFAULT_FBX, help="Output FBX path")
    parser.add_argument("--render", default=None, help="Directory to render preview PNGs")
    return parser.parse_args(argv)


if __name__ == "__main__":
    args = parse_args()
    init_scene()
    mesh_obj = build_mesh()
    rig = build_rig(mesh_obj)
    # Weights are by vertex group name; the groups were made in build_mesh, so they match the bones.
    animate(rig)
    tris = sum(len(p.vertices) - 2 for p in mesh_obj.data.polygons)
    print(f"Stick figure: {len(mesh_obj.data.vertices)} verts, {tris} triangles, {len(rig.data.bones)} bones, "
          f"{len(bpy.data.actions)} clips.")
    export_fbx(args.out)
    if args.render:
        render_previews(args.render, rig)
