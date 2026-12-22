"""Turn the one-piece patrol car model into a game-ready GLB.

    pip install bpy
    python tools/prepare_car.py car.blend assets/cars/riverton_patrol.glb

Splits off the four wheels and the red roof lamps, scales to real size, and puts the
origin midway between the axles at wheel-centre height. Each wheel's origin is its hub.
Prints the measurements that VehicleSpec needs.
"""
import sys
import bpy
from mathutils import Matrix, Vector

LENGTH = 5.4  # metres, bumper to bumper
# Boxes in the source model's own units (it is 1.0 long, nose towards -Y).
WHEELS = {
    "WheelFrontLeft": ((0.13, -0.40, -0.18), (0.19, -0.255, -0.035)),
    "WheelFrontRight": ((-0.19, -0.40, -0.18), (-0.13, -0.255, -0.035)),
    "WheelRearLeft": ((0.13, 0.148, -0.18), (0.19, 0.293, -0.035)),
    "WheelRearRight": ((-0.19, 0.148, -0.18), (-0.13, 0.293, -0.035)),
}


def islands(mesh, positions):
    """Vertex groups that are physically connected, treating coincident vertices as joined."""
    parent = list(range(len(positions)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    seen = {}
    for i, p in enumerate(positions):
        key = tuple(round(c, 4) for c in p)
        parent[find(i)] = find(seen.setdefault(key, i))
    for e in mesh.edges:
        parent[find(e.vertices[0])] = find(e.vertices[1])
    groups = {}
    for i in range(len(positions)):
        groups.setdefault(find(i), []).append(i)
    return list(groups.values())


def bounds(points):
    return (Vector(min(p[i] for p in points) for i in range(3)), Vector(max(p[i] for p in points) for i in range(3)))


def classify(low, high):
    for name, (a, b) in WHEELS.items():
        if all(low[i] >= a[i] and high[i] <= b[i] for i in range(3)):
            return name
    return "Body"


source, target = sys.argv[-2:]
bpy.ops.wm.open_mainfile(filepath=source, use_scripts=False)
car = next(o for o in bpy.data.objects if o.type == "MESH")
car.data.transform(car.matrix_world)
car.matrix_world = Matrix.Identity(4)
mesh = car.data
positions = [v.co.copy() for v in mesh.vertices]

owner = {}
for group in islands(mesh, positions):
    name = classify(*bounds([positions[i] for i in group]))
    for i in group:
        owner[i] = name

hubs = {}
for name in WHEELS:
    low, high = bounds([positions[i] for i, n in owner.items() if n == name])
    hubs[name] = (low + high) / 2
    radius = (high.z - low.z) / 2
origin = sum(hubs.values(), Vector()) / 4
origin.x = 0

for name in ["Body", *WHEELS]:
    part = car.copy()
    part.data = mesh.copy()
    part.name = part.data.name = name
    bpy.context.scene.collection.objects.link(part)
    bpy.ops.object.select_all(action="DESELECT")
    part.select_set(True)
    bpy.context.view_layer.objects.active = part
    for v in part.data.vertices:
        v.select = owner[v.index] != name
    for p in part.data.polygons:
        p.select = all(part.data.vertices[i].select for i in p.vertices)
    for e in part.data.edges:
        e.select = all(part.data.vertices[i].select for i in e.vertices)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_mode(type="VERT")
    bpy.ops.mesh.delete(type="VERT")
    bpy.ops.object.mode_set(mode="OBJECT")
    pivot = hubs.get(name, origin)
    # Scale up and turn the nose round: glTF maps Blender +Y to -Z, which is Godot's forward.
    turn = Matrix.Rotation(3.141592653589793, 4, "Z") @ Matrix.Scale(LENGTH, 4)
    part.data.transform(turn @ Matrix.Translation(-pivot))
    part.location = turn @ (pivot - origin)
    low, high = bounds([v.co for v in part.data.vertices])
    print(f"{name}: {len(part.data.vertices)} verts, at {[round(c, 3) for c in part.location]}, "
          f"local {[round(c, 3) for c in low]} to {[round(c, 3) for c in high]}")

bpy.data.objects.remove(car)
print(f"wheel radius {radius * LENGTH:.3f}, wheelbase {abs(hubs['WheelRearLeft'].y - hubs['WheelFrontLeft'].y) * LENGTH:.3f}, "
      f"track {abs(hubs['WheelRearLeft'].x - hubs['WheelRearRight'].x) * LENGTH:.3f}")
bpy.ops.export_scene.gltf(filepath=target, export_format="GLB", export_image_format="JPEG", export_jpeg_quality=92, export_yup=True)
