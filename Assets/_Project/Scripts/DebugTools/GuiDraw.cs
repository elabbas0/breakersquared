using UnityEngine;

namespace Breaker.DebugTools
{
    /// <summary>Immediate-mode 2D primitives for IMGUI overlays (works in every render pipeline).</summary>
    public static class GuiDraw
    {
        public static void Line(Vector2 a, Vector2 b, Color color, float width = 2f)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            Matrix4x4 saved = GUI.matrix;
            Color savedColor = GUI.color;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.color = color;
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, len, width), Texture2D.whiteTexture);
            GUI.matrix = saved;
            GUI.color = savedColor;
        }

        public static void Rect(Rect r, Color color)
        {
            Color saved = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = saved;
        }

        public static void Dot(Vector2 p, Color color, float size = 6f) =>
            Rect(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), color);

        public static void Circle(Vector2 c, float radius, Color color, int segments = 32, float width = 1.5f)
        {
            Vector2 prev = c + new Vector2(radius, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                Vector2 p = c + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
                Line(prev, p, color, width);
                prev = p;
            }
        }

        /// <summary>Horizontal bar for a 0..1 value.</summary>
        public static void Bar(Rect r, float value01, Color fill)
        {
            Rect(r, new Color(0f, 0f, 0f, 0.5f));
            Rect(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value01), r.height), fill);
        }

        /// <summary>World point → IMGUI point. False if behind the camera.</summary>
        public static bool WorldToGui(Camera cam, Vector3 world, out Vector2 gui)
        {
            Vector3 s = cam.WorldToScreenPoint(world);
            gui = new Vector2(s.x, Screen.height - s.y);
            return s.z > 0.05f;
        }

        public static void WorldLine(Camera cam, Vector3 a, Vector3 b, Color color, float width = 2f)
        {
            if (WorldToGui(cam, a, out Vector2 ga) && WorldToGui(cam, b, out Vector2 gb)) Line(ga, gb, color, width);
        }

        public static void WorldDot(Camera cam, Vector3 p, Color color, float size = 6f)
        {
            if (WorldToGui(cam, p, out Vector2 g)) Dot(g, color, size);
        }
    }
}
