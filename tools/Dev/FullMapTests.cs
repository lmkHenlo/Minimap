using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The hold-to-show full map: tee straight below the pin, the whole hole in a large panel, on the left by default.</summary>
    internal static partial class Tests
    {
        private static void FullMapTests()
        {
            var canvas = new Vector2(1920f, 1080f);
            var tee = new Vector2(10f, -50f);
            var cup = new Vector2(130f, 110f); // off to the north-east of the tee
            var boundary = new List<Vector2> { new Vector2(-20f, -80f), new Vector2(170f, -70f), new Vector2(180f, 150f), new Vector2(90f, 160f), new Vector2(-30f, 20f) };
            var polygons = new List<IReadOnlyList<Vector2>> { boundary };
            FullMapView v = FullMap.Fit(tee, cup, polygons, new Rect(-100f, -100f, 400f, 400f), canvas);
            var f = new MapFrame { CentreWorld = v.CentreWorld, YawDeg = v.YawDeg, MetresAcross = v.MetresAcross, SizePx = v.PanelSize };
            Vector2 t = f.WorldToMap(tee), c = f.WorldToMap(cup);
            Check(Mathf.Abs(t.x - c.x) < 0.01f, $"the tee is straight below the pin ({t.x:0.00} vs {c.x:0.00})");
            Check(c.y > t.y, "the pin is at the top, the tee at the bottom");
            Vector2 half = v.PanelSize * 0.5f;
            bool allIn = true;
            foreach (Vector2 p in boundary)
            {
                Vector2 m = f.WorldToMap(p);
                allIn &= Mathf.Abs(m.x) <= half.x + 0.01f && Mathf.Abs(m.y) <= half.y + 0.01f;
            }
            Check(allIn, "the whole playable area fits in the panel");
            Check(v.PanelSize.y <= 0.88f * canvas.y + 0.01f && v.PanelSize.x <= 0.92f * canvas.x + 0.01f, $"the panel stays within the screen ({v.PanelSize})");
            Check(Mathf.Abs(v.PanelSize.y - 0.88f * canvas.y) < 0.01f || Mathf.Abs(v.PanelSize.x - 0.92f * canvas.x) < 0.01f, "and fills it one way");

            // A very wide hole (once turned) fills the width instead.
            var wide = new List<IReadOnlyList<Vector2>> { new List<Vector2> { new Vector2(-400f, -10f), new Vector2(400f, -10f), new Vector2(400f, 10f), new Vector2(-400f, 10f) } };
            FullMapView w = FullMap.Fit(new Vector2(0f, -5f), new Vector2(0f, 5f), wide, default, canvas);
            Check(Mathf.Abs(w.PanelSize.x - 0.92f * canvas.x) < 0.01f && w.PanelSize.y < 0.88f * canvas.y, $"a wide hole fills the width ({w.PanelSize})");

            // No tee: north up, fitted to the map's rectangle.
            FullMapView n = FullMap.Fit(null, new Vector2(150f, 60f), null, new Rect(0f, 0f, 200f, 100f), canvas);
            Check(Mathf.Abs(n.YawDeg) < 0.001f && Vector2.Distance(n.CentreWorld, new Vector2(100f, 50f)) < 0.5f, "no tee: north up, centred on the map");

            // Where the panel sits: on the left edge by default, else centred or on the right; always centred top to bottom.
            var panel = new Vector2(600f, 900f);
            Rect left = FullMap.PanelRect(panel, canvas, FullMapPosition.Left);
            Rect mid = FullMap.PanelRect(panel, canvas, FullMapPosition.Centre);
            Rect right = FullMap.PanelRect(panel, canvas, FullMapPosition.Right);
            Check(Mathf.Abs(left.xMin - 0.02f * canvas.x) < 0.01f, $"Left: 2% in from the left edge ({left.xMin})");
            Check(Mathf.Abs(mid.center.x - 0.5f * canvas.x) < 0.01f, $"Centre: in the middle ({mid.center.x})");
            Check(Mathf.Abs(right.xMax - 0.98f * canvas.x) < 0.01f, $"Right: 2% in from the right edge ({right.xMax})");
            Check(left.size == panel && Mathf.Abs(left.center.y - 0.5f * canvas.y) < 0.01f && Mathf.Abs(right.center.y - 0.5f * canvas.y) < 0.01f, "the panel keeps its size and is centred top to bottom");
            Rect huge = FullMap.PanelRect(new Vector2(0.92f * canvas.x, 500f), canvas, FullMapPosition.Left);
            Check(huge.xMin >= 0f && huge.xMax <= canvas.x, $"a panel as wide as allowed stays on screen ({huge.xMin:0}..{huge.xMax:0})");

            // The view model on the full map: fixed frame, the arrow where you are (not the centre), PIN from you.
            var state = new ViewState();
            ViewInputs inputs = BaseInputs();
            inputs.LocalPos = new Vector3(20f, 0f, -30f);
            inputs.Cup = new Vector3(cup.x, 0f, cup.y);
            inputs.FixedView = true;
            inputs.FixedCentre = v.CentreWorld;
            inputs.FixedYawDeg = v.YawDeg;
            inputs.MetresAcross = v.MetresAcross;
            inputs.SizePx = v.PanelSize;
            inputs.OffsetFraction = 0f;
            ViewModel.Build(inputs, state);
            Check(Vector2.Distance(state.Frame.CentreWorld, v.CentreWorld) < 0.001f && Mathf.Abs(state.Frame.YawDeg - v.YawDeg) < 0.001f && state.Frame.CentreOffsetY == 0f,
                  "the full map's frame is fixed: it doesn't follow you or turn with the camera");
            Check((Find(state, MarkerKind.LocalArrow).MapPos - state.Frame.WorldToMap(new Vector2(20f, -30f))).magnitude < 0.01f, "your arrow is where you are");
            Check(Mathf.Abs(ViewModel.PinMetres(state, inputs.Cup) - Vector2.Distance(new Vector2(20f, -30f), cup)) < 0.001f, "PIN is still from you");
        }
    }
}
