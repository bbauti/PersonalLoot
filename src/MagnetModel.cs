using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace PersonalLoot
{
    /// <summary>Builds the horseshoe in code, so the mod needs no asset bundle.</summary>
    internal static class MagnetModel
    {
        private const float ArcRadius = 0.5f;
        private const float HalfThickness = 0.18f;
        private const float RedLeg = 0.45f;
        private const float SteelLeg = 0.35f;
        private const int ArcSteps = 14;

        public static GameObject Create()
        {
            // An inactive parent keeps the template from running until the game instantiates it.
            var holder = new GameObject("PersonalLootPrefabs");
            holder.SetActive(false);
            Object.DontDestroyOnLoad(holder);

            var model = new GameObject("PickupPersonalMagnet");
            model.transform.SetParent(holder.transform, false);
            var mesh = new GameObject("mdlPersonalMagnet");
            mesh.transform.SetParent(model.transform, false);
            mesh.transform.localRotation = Quaternion.Euler(0f, 0f, 25f);
            mesh.AddComponent<MeshFilter>().sharedMesh = BuildMesh();

            Shader shader = Addressables.LoadAssetAsync<Shader>("RoR2/Base/Shaders/HGStandard.shader").WaitForCompletion();
            mesh.AddComponent<MeshRenderer>().sharedMaterials = new[]
            {
                Painted(shader, "matPersonalMagnetRed", new Color(0.75f, 0.08f, 0.08f)),
                Painted(shader, "matPersonalMagnetSteel", new Color(0.8f, 0.84f, 0.88f))
            };

            var panel = model.AddComponent<ModelPanelParameters>();
            panel.focusPointTransform = ChildAt(model, "FocusPoint", Vector3.zero);
            panel.cameraPositionTransform = ChildAt(model, "CameraPosition", new Vector3(0f, 0.3f, -3f));
            panel.minDistance = 1.5f;
            panel.maxDistance = 5f;
            return model;
        }

        private static Material Painted(Shader shader, string name, Color color)
        {
            return new Material(shader) { name = name, color = color };
        }

        private static Transform ChildAt(GameObject parent, string name, Vector3 position)
        {
            Transform child = new GameObject(name).transform;
            child.SetParent(parent.transform, false);
            child.localPosition = position;
            return child;
        }

        private static Mesh BuildMesh()
        {
            var vertices = new List<Vector3>();
            var red = new List<int>();
            var steel = new List<int>();

            Vector3 left = Vector3.left * ArcRadius;
            Vector3 right = Vector3.right * ArcRadius;
            Vector3 redEnd = Vector3.down * RedLeg;
            Vector3 steelEnd = Vector3.down * (RedLeg + SteelLeg);

            Segment(vertices, steel, left + steelEnd, Vector3.left, left + redEnd, Vector3.left);
            Segment(vertices, red, left + redEnd, Vector3.left, left, Vector3.left);
            for (int i = 0; i < ArcSteps; i++)
            {
                Vector3 from = OnArc(i);
                Vector3 to = OnArc(i + 1);
                Segment(vertices, red, from * ArcRadius, from, to * ArcRadius, to);
            }
            Segment(vertices, red, right, Vector3.right, right + redEnd, Vector3.right);
            Segment(vertices, steel, right + redEnd, Vector3.right, right + steelEnd, Vector3.right);
            Cap(vertices, steel, left + steelEnd);
            Cap(vertices, steel, right + steelEnd);

            var mesh = new Mesh { name = "mdlPersonalMagnet", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(red, 0);
            mesh.SetTriangles(steel, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 OnArc(int step)
        {
            float angle = Mathf.PI * (1f - step / (float)ArcSteps);
            return new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
        }

        /// <summary>Square tube between two points, both described by their centre and outward direction.</summary>
        private static void Segment(List<Vector3> vertices, List<int> triangles, Vector3 from, Vector3 fromOut, Vector3 to, Vector3 toOut)
        {
            Vector3 front = Vector3.back * HalfThickness;
            fromOut *= HalfThickness;
            toOut *= HalfThickness;
            Quad(vertices, triangles, from + fromOut + front, to + toOut + front, to - toOut + front, from - fromOut + front);
            Quad(vertices, triangles, from - fromOut - front, to - toOut - front, to + toOut - front, from + fromOut - front);
            Quad(vertices, triangles, from + fromOut - front, to + toOut - front, to + toOut + front, from + fromOut + front);
            Quad(vertices, triangles, from - fromOut + front, to - toOut + front, to - toOut - front, from - fromOut - front);
        }

        private static void Cap(List<Vector3> vertices, List<int> triangles, Vector3 centre)
        {
            Vector3 x = Vector3.right * HalfThickness;
            Vector3 z = Vector3.forward * HalfThickness;
            Quad(vertices, triangles, centre - x - z, centre + x - z, centre + x + z, centre - x + z);
        }

        private static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int first = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }
    }
}
