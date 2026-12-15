using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Cartography
{
    /// <summary>
    /// Draws a <see cref="MapDrawing"/>'s strokes over a <see cref="MapView"/>, on the layer the view shows. Give it the
    /// same rect as the view (same pivot too), under a <see cref="RectMask2D"/> so lines stop at the edge of the map.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    [AddComponentMenu("UI/Cartography/Map Ink")]
    public sealed class MapInk : MaskableGraphic
    {
        public const string ShaderResource = "Cartography/InkStroke";

        const int MaxVertices = 64000;
        const float Feather = 1.5f; // canvas units past the line's edge, for smoothing

        [Tooltip("Lines never get thinner than this on screen (canvas units), however far the map is zoomed out.")]
        [SerializeField, Min(0.5f)] float minWidth = 2f;

        static Material shared;

        MapView view;
        MapDrawing drawing;
        MapStroke live;
        int livePoints;
        int version;
        int shownLayer;
        Vector2 shownOrigin;
        float shownScale;

        public MapView View { get => view; set { view = value; SetVerticesDirty(); } }
        public MapDrawing Drawing { get => drawing; set { drawing = value; SetVerticesDirty(); } }
        /// <summary>A stroke still being drawn, shown on top of the drawing. Null for none.</summary>
        public MapStroke Live { get => live; set { live = value; SetVerticesDirty(); } }

        public override Material material
        {
            get
            {
                if (m_Material != null)
                    return m_Material;
                if (shared == null)
                {
                    var s = Resources.Load<Shader>(ShaderResource);
                    if (s == null)
                        return base.material;
                    shared = new Material(s) { name = "Map Ink", hideFlags = HideFlags.DontSave };
                }
                return shared;
            }
            set => base.material = value;
        }

        void LateUpdate()
        {
            if (view == null)
                return;
            // Only remade when something moved or changed.
            var origin = view.WorldToLocal(Vector3.zero);
            float scale = view.UnitsPerMetre;
            int layer = view.CurrentLayer != null ? view.CurrentLayer.Index : int.MinValue;
            int drawn = drawing != null ? drawing.Version : 0;
            int points = live != null ? live.Points.Count : 0;
            if (origin == shownOrigin && scale == shownScale && layer == shownLayer && drawn == version && points == livePoints)
                return;
            shownOrigin = origin;
            shownScale = scale;
            shownLayer = layer;
            version = drawn;
            livePoints = points;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (view == null || view.CurrentLayer == null)
                return;
            int layer = view.CurrentLayer.Index;
            var origin = view.WorldToLocal(Vector3.zero);
            float scale = view.UnitsPerMetre;

            int room = MaxVertices - (Visible(live, layer, origin, scale) ? VerticesOf(live) : 0);
            int first = 0;
            var strokes = drawing != null ? drawing.Strokes : System.Array.Empty<MapStroke>();
            // Too much to draw at once: the oldest lines go.
            for (int i = strokes.Count - 1; i >= 0; i--)
            {
                if (!Visible(strokes[i], layer, origin, scale))
                    continue;
                room -= VerticesOf(strokes[i]);
                if (room < 0)
                {
                    first = i + 1;
                    break;
                }
            }
            for (int i = first; i < strokes.Count; i++)
                if (Visible(strokes[i], layer, origin, scale))
                    AddStroke(vh, strokes[i], origin, scale);
            if (Visible(live, layer, origin, scale))
                AddStroke(vh, live, origin, scale);
        }

        static int VerticesOf(MapStroke stroke) => stroke.Points.Count * 2 + 4;

        bool Visible(MapStroke stroke, int layer, Vector2 origin, float scale)
        {
            if (stroke == null || stroke.Layer != layer || stroke.Points.Count == 0)
                return false;
            var rect = rectTransform.rect;
            float margin = Mathf.Max(stroke.Width * scale, minWidth) + Feather;
            var min = origin + stroke.Bounds.min * scale;
            var max = origin + stroke.Bounds.max * scale;
            return max.x >= rect.xMin - margin && min.x <= rect.xMax + margin
                && max.y >= rect.yMin - margin && min.y <= rect.yMax + margin;
        }

        // A strip two vertices wide. UV0: x across the line and y past its ends, in half widths, so the shader can round
        // the ends and smooth the edges.
        void AddStroke(VertexHelper vh, MapStroke stroke, Vector2 origin, float scale)
        {
            var points = stroke.Points;
            int count = points.Count;
            float half = Mathf.Max(stroke.Width * scale, minWidth) * 0.5f;
            float outer = half + Feather;
            float edge = outer / half;
            Color32 ink = (Color)stroke.Color * color;

            Vector2 At(int i) => origin + points[i] * scale;
            Vector2 Direction(int from) => count < 2 ? Vector2.right : (points[from + 1] - points[from]).normalized;

            var start = Direction(0);
            Pair(vh, At(0) - start * outer, Left(start) * outer, edge, edge, ink);
            for (int i = 0; i < count; i++)
            {
                var before = Left(Direction(Mathf.Max(0, i - 1)));
                var after = i < count - 1 ? Left(Direction(i)) : before;
                var mitre = before + after;
                // Doubling straight back has no mitre.
                mitre = mitre.sqrMagnitude < 0.01f ? before : mitre.normalized;
                float stretch = 1f / Mathf.Max(Vector2.Dot(mitre, before), 0.6f);
                Pair(vh, At(i), mitre * (outer * stretch), edge, 0f, ink);
            }
            var end = Direction(Mathf.Max(0, count - 2));
            Pair(vh, At(count - 1) + end * outer, Left(end) * outer, edge, edge, ink);

            int firstVertex = vh.currentVertCount - VerticesOf(stroke);
            for (int v = firstVertex; v < vh.currentVertCount - 2; v += 2)
            {
                vh.AddTriangle(v, v + 1, v + 3);
                vh.AddTriangle(v, v + 3, v + 2);
            }
        }

        static Vector2 Left(Vector2 d) => new(-d.y, d.x);

        static void Pair(VertexHelper vh, Vector2 centre, Vector2 side, float across, float past, Color32 ink)
        {
            vh.AddVert(centre + side, ink, new Vector4(across, past));
            vh.AddVert(centre - side, ink, new Vector4(-across, past));
        }
    }
}
