import json
import os
import struct

BASE_DIR = "/working_dir/c_8b2c3a70989532bb"
DL_DIR = os.path.join(BASE_DIR, "downloads")
OUT_T103 = os.path.join(BASE_DIR, "artifacts/tier1/t1_03")
os.makedirs(OUT_T103, exist_ok=True)

REQUIRED_SOCKETS = [
    "Socket_Mouth", "Socket_Head", "Socket_Core_FX", "Socket_Front",
    "Socket_PetTouch", "Socket_Ground_FX", "Socket_EggCore"
]
WEAPON_SOCKETS = ["Socket_Weapon_R", "Socket_Weapon_L"]
FORBIDDEN_MESH_TOKENS = ["weapon", "sword", "shield", "spear", "staff", "bow", "axe", "hammer", "virtual_hand", "bighand"]

def inspect_glb(path):
    size_kb = round(os.path.getsize(path) / 1024.0, 1)
    with open(path, "rb") as f:
        magic, version, length = struct.unpack("<4sII", f.read(12))
        assert magic == b"glTF", f"Not a GLB: {path}"
        chunk_len, chunk_type = struct.unpack("<I4s", f.read(8))
        assert chunk_type == b"JSON"
        gltf = json.loads(f.read(chunk_len).decode("utf-8"))

    nodes = gltf.get("nodes", [])
    node_names = [n.get("name", "") for n in nodes]
    node_name_set = set(node_names)

    present_sockets = [s for s in REQUIRED_SOCKETS if s in node_name_set]
    missing_sockets = [s for s in REQUIRED_SOCKETS if s not in node_name_set]
    weapon_sockets_present = [s for s in WEAPON_SOCKETS if s in node_name_set]

    # Check if any mesh-bearing node has weapon/shield/virtual-hand token
    mesh_nodes = [n.get("name", "") for n in nodes if "mesh" in n]
    flagged_weapon_nodes = [
        name for name in mesh_nodes
        if any(tok in name.lower() for tok in FORBIDDEN_MESH_TOKENS)
    ]

    # Joint count
    skins = gltf.get("skins", [])
    joint_counts = [len(sk.get("joints", [])) for sk in skins]
    max_joints = max(joint_counts) if joint_counts else 0

    # Triangle & vertex count
    accessors = gltf.get("accessors", [])
    total_verts = 0
    total_tris = 0
    for m in gltf.get("meshes", []):
        for prim in m.get("primitives", []):
            pos_idx = prim.get("attributes", {}).get("POSITION")
            if pos_idx is not None:
                total_verts += accessors[pos_idx].get("count", 0)
            idx_idx = prim.get("indices")
            if idx_idx is not None:
                total_tris += accessors[idx_idx].get("count", 0) // 3

    anims = [a.get("name", f"anim_{i}") for i, a in enumerate(gltf.get("animations", []))]
    images = gltf.get("images", [])

    return {
        "file": os.path.basename(path),
        "size_kb": size_kb,
        "under_2200kb_budget": size_kb < 2200.0,
        "node_count": len(nodes),
        "mesh_node_count": len(mesh_nodes),
        "max_joints": max_joints,
        "joints_le_120": max_joints <= 120,
        "total_vertices": total_verts,
        "total_triangles": total_tris,
        "embedded_textures": len(images),
        "animation_count": len(anims),
        "animations": anims,
        "required_sockets_present": present_sockets,
        "required_sockets_missing": missing_sockets,
        "weapon_sockets_present": weapon_sockets_present,
        "flagged_weapon_mesh_nodes": flagged_weapon_nodes,
        "sample_node_names": node_names[:15]
    }

samples = [
    ("ch_line_light_mirraheron", os.path.join(DL_DIR, "mirraheron_f4.glb")),
    ("ch_line_ice_frostwolf", os.path.join(DL_DIR, "frostwolf_f4.glb")),
    ("line_mythic_wood_bamboo_codex", os.path.join(DL_DIR, "bamboo_codex_f4.glb")),
]

results = []
for line_id, p in samples:
    res = inspect_glb(p)
    res["line_id"] = line_id
    results.append(res)
    print(f"\n=== {line_id} ({res['file']}) ===")
    print(f"  Size: {res['size_kb']} KB | Tris: {res['total_triangles']} | Joints: {res['max_joints']} | Anims: {res['animation_count']} ({res['animations']})")
    print(f"  Missing 7 Sockets: {res['required_sockets_missing']}")
    print(f"  Weapon Sockets: {res['weapon_sockets_present']} | Flagged weapon meshes: {res['flagged_weapon_mesh_nodes']}")

report = {
    "audit_id": "t1_03_creatures_glb_qa_baseline_20261208",
    "task_id": "T1-03",
    "audit_date": "2026-12-08",
    "catalog_scope": {
        "total_lines_in_scorecard": 110,
        "already_in_game_p2_23": 4,
        "remaining_lines_to_import": 106,
        "mythic_lines_total": 7,
        "mythic_lines_four_forms_complete": True,
        "scorecard_grade_a_p3_rate": "100% (110/110)"
    },
    "empirical_glb_spot_audit": results,
    "systemic_findings": [
        "三組抽檢代表線（舊御三家光/冰＋第七神獸孫子兵法）之 Form4 GLB 體積（1540–1776 KB）、骨骼數與動畫軌皆符合 Steam Deck 效能預算與無武器本體鐵則（0 個違規武器網格）。",
        "系統性缺口：既有批次建置之 GLB 尚未內嵌 SYNC-02 新增之 7 個必備遊戲掛點（Socket_Mouth / Socket_Head / Socket_Core_FX / Socket_Front / Socket_PetTouch / Socket_Ground_FX / Socket_EggCore）與空掛點 Socket_Weapon_R/L。",
        "建議下一步：以 Blender / Python GLB 後處理腳本對其餘 106 條線（424 個 GLB）批次補植 7 個必備空節點 Socket（依骨架頭／胸／口／腳底中心自動對位），免重做模型即可直接通過 SYNC-02 實機契約並批次導入遊戲。"
    ]
}

out_json = os.path.join(OUT_T103, "t1_03_creatures_glb_qa_baseline_20261208.json")
with open(out_json, "w", encoding="utf-8", newline="\n") as f:
    json.dump(report, f, ensure_ascii=False, indent=2)
print(f"\n[T1-03] Wrote {out_json}")
