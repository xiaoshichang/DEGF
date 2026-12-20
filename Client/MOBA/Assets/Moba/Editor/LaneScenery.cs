using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Moba.Editor
{
    /// <summary>从场景中的原始障碍布置岩壁、林带和阵营地标。运行期只加载烘焙结果。</summary>
    internal sealed class LaneScenery
    {
        private readonly Transform _root;
        private readonly Material _slate = Material("Basalt", new Color(.28f, .34f, .37f));
        private readonly Material _brass = Material("Brass", new Color(.84f, .64f, .33f));
        private readonly Material _blue = Material("Dawn", new Color(.1f, .85f, 1), true);
        private readonly Material _red = Material("Dusk", new Color(1, .27f, .17f), true);
        private readonly System.Random _random = new System.Random(71);

        public LaneScenery(Transform root)
        {
            _root = root;
        }

        private static Material Material(string name, Color tint, bool glow = false)
        {
            string path = LaneBaker.Folder + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find(name == "Riverstone" ? "Moba/Riverstone" : "Universal Render Pipeline/Lit"));
                if (name != "Riverstone")
                {
                    mat.color = tint;
                    mat.SetFloat("_Smoothness", .16f);
                    if (glow)
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", tint.linear * 1.8f);
                    }
                }
                AssetDatabase.CreateAsset(mat, path);
            }
            return mat;
        }

        private Transform Piece(PrimitiveType type, Material mat, Vector3 position, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.name = mat.name;
            go.transform.SetParent(_root, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            return go.transform;
        }

        private void Prop(string name, Vector3 position, Vector3 scale)
        {
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(LaneBaker.Folder + name + "/" + name + ".prefab");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(original, _root);
            var t = instance.transform;
            t.localPosition = position;
            t.localRotation = Quaternion.Euler(0, _random.Next(360), 0);
            t.localScale = scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            foreach (var collider in instance.GetComponentsInChildren<Collider>())
            {
                collider.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
            }
        }

        public void Build(BoxCollider[] boxes)
        {
            Piece(PrimitiveType.Plane, Material("Riverstone", Color.white), Vector3.zero, Vector3.one * 20);
            foreach (var box in boxes)
            {
                if (!box.name.StartsWith("Wall "))
                {
                    continue;
                }
                var b = box.bounds;
                var p = new Vector3(b.center.x, 0, b.center.z);
                switch (box.name)
                {
                    case "Wall Fountain":
                        Prop("Env_Fountain_01", p, Vector3.one * .96f);
                        break;
                    case "Wall Beacon":
                        Beacon(p, p.x < 0 ? _blue : _red);
                        break;
                    case "Wall Rim":
                        Rim(b);
                        break;
                    default:
                        Rocks(p, b.size.x, b.size.z);
                        break;
                }
            }

            // 这里只包含静态布景。实体在开局时单独创建，保留模型自身的投影设置。
            foreach (var renderer in _root.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            }
        }

        private void Beacon(Vector3 p, Material light)
        {
            Piece(PrimitiveType.Cylinder, _slate, p + Vector3.up * .24f, new Vector3(1.9f, .24f, 1.9f));
            Piece(PrimitiveType.Cylinder, _brass, p + Vector3.up * .49f, new Vector3(1.55f, .07f, 1.55f));
            Piece(PrimitiveType.Cube, _slate, p + Vector3.up, new Vector3(.88f, 1, .88f)).Rotate(0, 45, 0);
            Piece(PrimitiveType.Cylinder, _brass, p + Vector3.up * 1.53f, new Vector3(1.35f, .09f, 1.35f));
            Piece(PrimitiveType.Cube, light, p + Vector3.up * 2.34f, new Vector3(.59f, .83f, .59f)).Rotate(45, 0, 45);
            Piece(PrimitiveType.Cylinder, _brass, p + Vector3.up * 3.07f, new Vector3(.4f, .05f, .4f));
            Piece(PrimitiveType.Cylinder, light, p + Vector3.up * .67f, new Vector3(1.22f, .045f, 1.22f));
        }

        private void Rim(Bounds b)
        {
            bool alongX = b.size.x > b.size.z;
            float length = alongX ? b.size.x : b.size.z;
            float edge = alongX ? b.center.z : b.center.x;
            edge -= Mathf.Sign(edge) * ((alongX ? b.extents.z : b.extents.x) - 2.2f);
            for (float d = 2; d < length; d += 5)
            {
                var p = alongX ? new Vector3(b.min.x + d, 0, edge) : new Vector3(edge, 0, b.min.z + d);
                Prop("Env_Rock_Cliff_02", p, new Vector3(.55f, .12f, .52f));
                Prop("Env_Tree_Large_01", p + Vector3.up * .45f, Vector3.one * (.39f + .01f * _random.Next(15)));
                Prop("Env_Tree_Round_03", p + new Vector3(1.7f, .5f, -.4f), Vector3.one * .52f);
            }
        }

        private void Rocks(Vector3 p, float width, float depth)
        {
            Piece(PrimitiveType.Cube, _slate, p + Vector3.up * .04f, new Vector3(width, .08f, depth));
            int nx = Mathf.CeilToInt(width / 3.6f), nz = Mathf.CeilToInt(depth / 3.6f);
            float w = width / nx, d = depth / nz;
            for (int x = 0; x < nx; ++x)
            {
                for (int z = 0; z < nz; ++z)
                {
                    var pos = p + new Vector3((x + .5f) * w - width / 2, .19f, (z + .5f) * d - depth / 2);
                    float height = .053f + .008f * _random.Next(5);
                    Prop("Env_Rock_Cliff_02", pos, new Vector3(w * .107f, height, d * .107f));
                    if ((x + z) % 2 == 0 && Mathf.Min(width, depth) >= 2)
                    {
                        Prop("Env_Tree_Round_03", pos + Vector3.up * .6f, Vector3.one * (.24f + .018f * _random.Next(7)));
                    }
                }
            }
        }
    }
}
