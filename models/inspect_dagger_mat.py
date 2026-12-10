import bpy

SRC = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\Double Dagger Stab.fbx"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
for mat in bpy.data.materials:
    print("MAT", mat.name, "nodes", mat.use_nodes)
    if not mat.node_tree:
        print("  color", tuple(mat.diffuse_color))
        continue
    for n in mat.node_tree.nodes:
        extra = ""
        if n.type == "TEX_IMAGE":
            extra = "img " + (n.image.name if n.image else "none")
        if n.type == "BSDF_PRINCIPLED":
            extra = "base " + str(tuple(round(c, 3) for c in n.inputs["Base Color"].default_value))
        print(" ", n.type, n.name, extra)
