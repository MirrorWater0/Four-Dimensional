"""Rebuild each airborne stone in its original envelope, keeping the animated object origins."""
import math
import random

import bpy
from mathutils import Euler, Vector, noise


def islands(mesh):
    adjacent = [[] for _ in mesh.vertices]
    for edge in mesh.edges:
        a, b = edge.vertices
        adjacent[a].append(b)
        adjacent[b].append(a)
    unseen = set(range(len(adjacent)))
    while unseen:
        stack = [min(unseen)]
        unseen.remove(stack[0])
        points = []
        while stack:
            index = stack.pop()
            points.append(mesh.vertices[index].co)
            for other in adjacent[index]:
                if other in unseen:
                    unseen.remove(other)
                    stack.append(other)
        yield points


def rebuild(obj, material, rng):
    verts, faces, colors = [], [], []
    for points in islands(obj.data):
        lo = Vector(tuple(min(p[i] for p in points) for i in range(3)))
        hi = Vector(tuple(max(p[i] for p in points) for i in range(3)))
        center = (hi + lo) * 0.5
        radius = (hi - lo).length * 0.31
        divisions = 10 if radius > 0.24 else (6 if radius > 0.11 else 3)
        size = Vector((rng.uniform(0.83, 1.30), rng.uniform(0.51, 0.83), rng.uniform(0.60, 1.20)))
        attitude = Euler(tuple(rng.uniform(-1.2, 1.2) for _ in range(3))).to_matrix()
        seed = Vector(tuple(rng.uniform(6, 80) for _ in range(3)))
        tone = rng.uniform(0.52, 0.90)
        planes = [(Vector(tuple(rng.uniform(-1, 1) for _ in range(3))).normalized(),
                   rng.uniform(0.53, 0.96)) for _ in range(9)]
        shared = {}

        def vertex(key):
            if key in shared:
                return shared[key]
            direction = Vector(key).normalized()
            extent = 1.0 / max(abs(v) for v in direction)
            for normal, distance in planes:
                facing = direction.dot(normal)
                if facing > 0:
                    extent = min(extent, distance / facing)
            q = direction * extent
            grain = noise.noise_vector(q * 2.3 + seed)[0]
            fine = noise.noise_vector(q * 6.4 + seed)[1]
            bedding = q.z + 0.24 * q.x + 0.14 * grain
            split = max(0.0, 1.0 - abs(math.sin(bedding * 7.6 + seed.z)) * 3.5)
            chipped = max(0.0, fine - 0.08) * max(0.0, q.x + 0.6)
            erosion = 1 + grain * 0.16 + fine * 0.055 - split * 0.095 - chipped * 0.25
            index = len(verts)
            verts.append(center + attitude @ (size * q * (radius * erosion)))
            colors.append((tone, max(0.05, 0.72 + grain * 0.32 - split * 0.48 - chipped), 0.5 + fine * 0.4, 1))
            shared[key] = index
            return index

        # Stitch all six patches at identical edge samples to keep the silhouette watertight.
        for axis in range(3):
            for sign in (-1, 1):
                grid = []
                for row in range(divisions + 1):
                    line = []
                    for col in range(divisions + 1):
                        key = [0, 0, 0]
                        key[axis] = sign * divisions
                        key[(axis+1) % 3] = sign * (2*col - divisions)
                        key[(axis+2) % 3] = 2*row - divisions
                        line.append(vertex(tuple(key)))
                    grid.append(line)
                for row in range(divisions):
                    for col in range(divisions):
                        faces.append((grid[row][col], grid[row][col+1], grid[row+1][col+1], grid[row+1][col]))
    mesh = bpy.data.meshes.new(obj.name + " fractured")
    mesh.from_pydata(verts, [], faces)
    mesh.materials.append(material)
    mesh.update()
    # Preserve the break between cleavage planes while softening small eroded chips.
    mesh.set_sharp_from_angle(angle=math.radians(42))
    for face in mesh.polygons:
        face.use_smooth = True
    attr = mesh.color_attributes.new(name="SanctumAO", type="FLOAT_COLOR", domain="POINT")
    attr.data.foreach_set("color", [v for color in colors for v in color])
    obj.data = mesh


def rebuild_floating(scene):
    material = bpy.data.materials.new("Fracture | weathered stone")
    objects = sorted((obj for obj in scene.objects if obj.name.startswith(("RelicDebris", "DriftRaft"))),
                     key=lambda obj: obj.name)
    for index, obj in enumerate(objects):
        rebuild(obj, material, random.Random(72603 + index))
    return objects
