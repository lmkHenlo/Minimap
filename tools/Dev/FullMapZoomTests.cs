using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>Zooming the full map toward you, kept inside the hole, back to the whole hole each time it opens.</summary>
    internal static partial class Tests
    {
        private static void FullMapZoomTests()
        {
            // A fitted view 100 m tall and 200 m wide (panel 2:1), centred on the origin, north up.
            var fit = new FullMapView { CentreWorld = Vector2.zero, YawDeg = 0f, MetresAcross = 100f, PanelSize = new Vector2(1000f, 500f) };
            FullMapView same = FullMap.Zoomed(fit, 1f, new Vector2(90f, 40f));
            Check(Near(same.MetresAcross, 100f) && Near(same.CentreWorld.x, 0f) && Near(same.CentreWorld.y, 0f), "zoom 1 is the fitted view");
            FullMapView mid = FullMap.Zoomed(fit, 2f, new Vector2(10f, -5f));
            Check(Near(mid.MetresAcross, 50f) && Near(mid.CentreWorld.x, 10f) && Near(mid.CentreWorld.y, -5f) && Near(mid.YawDeg, 0f)
                  && Near(mid.PanelSize.x, 1000f), "zoom 2 halves the view and centres on you; the panel and turn stay");
            FullMapView edge = FullMap.Zoomed(fit, 2f, new Vector2(90f, 40f));
            Check(Near(edge.CentreWorld.x, 50f) && Near(edge.CentreWorld.y, 25f), "near the edge the view stops at the hole's edge");

            // Turned 90 degrees (pin to the east of the tee): the clamp works in the turned frame.
            var turned = new FullMapView { CentreWorld = Vector2.zero, YawDeg = 90f, MetresAcross = 100f, PanelSize = new Vector2(1000f, 500f) };
            FullMapView te = FullMap.Zoomed(turned, 2f, new Vector2(40f, -90f));
            Check(Near(te.CentreWorld.x, 25f, 0.01f) && Near(te.CentreWorld.y, -50f, 0.01f), $"turned view clamps along its own axes ({te.CentreWorld})");

            Check(Near(FullMapZoom.Notches(120f), 1f) && Near(FullMapZoom.Notches(-240f), -2f), "120 per wheel notch");
            Check(Near(FullMapZoom.Notches(1f), 1f) && Near(FullMapZoom.Notches(-0.5f), -1f) && Near(FullMapZoom.Notches(0f), 0f), "small values count as one notch");
            Check(Near(FullMapZoom.MaxZoom(400f), 10f) && Near(FullMapZoom.MaxZoom(30f), 1f), "zoom stops at 40 m across, never below the fit");

            var z = new FullMapZoom();
            z.Update(true, 0f, 0f, 0.016f, 400f);
            Check(Near(z.Zoom, 1f), "opens at the whole hole");
            z.Update(true, 1f, 0f, 0.016f, 400f);
            Check(Near(z.Zoom, 1.25f), "a wheel notch up zooms in by a quarter");
            z.Update(true, -10f, 0f, 0.016f, 400f);
            Check(Near(z.Zoom, 1f), "can't zoom out past the whole hole");
            z.Update(true, 100f, 0f, 0.016f, 400f);
            Check(Near(z.Zoom, 10f), "can't zoom in past 40 m across");
            z.Update(true, 0f, 0f, 0.016f, 400f);
            z.Update(false, 0f, 0f, 0.016f, 400f);
            z.Update(true, 0f, 0f, 0.016f, 400f);
            Check(Near(z.Zoom, 1f), "opening again starts at the whole hole");

            z.Update(true, 0f, 1f, 1f, 400f);
            Check(Near(z.Zoom, Mathf.Pow(2f, FullMapZoom.StickDoublingsPerSecond), 0.01f), "right stick up zooms in smoothly");
            float before = z.Zoom;
            z.Update(true, 0f, 0.15f, 1f, 400f);
            Check(Near(z.Zoom, before), "small stick drift is ignored");
            z.Update(true, 0f, -1f, 10f, 400f);
            Check(Near(z.Zoom, 1f), "stick down zooms out to the whole hole");
        }
    }
}
