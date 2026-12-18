using UnityEngine;
using UnityEngine.UI;

namespace Minimap
{
    /// <summary>
    /// The shot line as one UI mesh: a dark edge, the ground-coloured line, the flag tick and the charge dot (lobbies you host only).
    /// Rebuilt only when the shot data, the charge or the view changes.
    /// </summary>
    internal sealed class RibbonGraphic : MaskableGraphic
    {
        private const float CoreWidth = 4f;
        private const float EdgeWidth = 7f;
        private static readonly Color32 Edge = new Color32(0, 0, 0, 120);
        private static readonly Color32 StaleColour = new Color32(170, 170, 170, 128);
        private static readonly Color32 Tick = new Color32(255, 255, 255, 255);
        private static readonly Color32 OverRed = new Color32(230, 50, 45, 255);

        private readonly Vector2[] _points = new Vector2[RibbonModel.SampleCount + 1];
        private Vector2[] _fanPoints = new Vector2[32];
        private RibbonModel _model;
        private FanModel _fan;
        private bool _showFan;
        private int _builtFanVersion = -1;
        private bool _builtShowFan;
        private MapFrame _frame;
        private RibbonState _state;
        private bool _showCharge;
        private bool _showFlag;

        private readonly Vector2[] _aimDashes = new Vector2[2 * 160];
        private bool _aimShow;
        private Vector2 _aimBall;
        private float _aimYaw;
        private static readonly Color32 AimCore = new Color32(255, 255, 255, 210);

        private int _builtVersion = -1;
        private MapFrame _builtFrame;
        private RibbonState _builtState;
        private int _builtCharge = -1;
        private bool _builtOver;
        private bool _builtShowCharge;

        /// <summary>The watched player's aim line (direction only), drawn under the shot line; see <see cref="AimLine"/>.</summary>
        internal void SetAimLine(bool show, Vector2 ballWorld, float yawDeg)
        {
            if (show == _aimShow && (!show || ((ballWorld - _aimBall).sqrMagnitude < 0.0025f && Mathf.Abs(Mathf.DeltaAngle(yawDeg, _aimYaw)) < 0.2f)))
                return;
            _aimShow = show;
            _aimBall = ballWorld;
            _aimYaw = yawDeg;
            SetVerticesDirty();
        }

        internal void Refresh(RibbonModel model, FanModel fan, bool fanVisible, MapFrame frame, float now, bool showFlag, bool showLine, bool hosting)
        {
            _model = model;
            _fan = fan;
            _frame = frame;
            RibbonState state = model.State(now);
            _state = ShotDisplay.Drawn(state, showLine);
            _showFan = ShotDisplay.FanShown(state, fanVisible, fan != null && fan.Complete);
            _showCharge = ShotDisplay.ChargeDotShown(_state, model.ChargeVisible(now), hosting);
            _showFlag = showFlag;

            bool changed = model.Version != _builtVersion || _state != _builtState || _showCharge != _builtShowCharge ||
                           _showFan != _builtShowFan || (_showFan && fan.Version != _builtFanVersion) ||
                           (_showCharge && (model.ChargeIndex != _builtCharge || model.Overcharged != _builtOver)) ||
                           FrameMoved(frame);
            if (!changed)
                return;
            _builtVersion = model.Version;
            _builtState = _state;
            _builtShowCharge = _showCharge;
            _builtCharge = model.ChargeIndex;
            _builtOver = model.Overcharged;
            _builtFrame = frame;
            _builtShowFan = _showFan;
            _builtFanVersion = fan != null ? fan.Version : -1;
            SetVerticesDirty();
        }

        private bool FrameMoved(MapFrame f)
        {
            float ppm = f.PixelsPerMetre;
            return (f.CentreWorld - _builtFrame.CentreWorld).magnitude * ppm > 0.5f ||
                   Mathf.Abs(Mathf.DeltaAngle(f.YawDeg, _builtFrame.YawDeg)) > 0.2f ||
                   Mathf.Abs(ppm - _builtFrame.PixelsPerMetre) > 1e-4f ||
                   Mathf.Abs(f.CentreOffsetY - _builtFrame.CentreOffsetY) > 0.5f ||
                   f.SizePx != _builtFrame.SizePx;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_aimShow)
            {
                int n = AimLine.Dashes(_frame, _aimBall, _aimYaw, AimLine.DashPx, AimLine.GapPx, _aimDashes);
                for (int i = 0; i < n; i++)
                    Line(vh, _aimDashes[2 * i], _aimDashes[2 * i + 1], 5f, Edge);
                for (int i = 0; i < n; i++)
                    Line(vh, _aimDashes[2 * i], _aimDashes[2 * i + 1], 2.5f, AimCore);
            }
            if (_showFan)
            {
                PopulateFan(vh);
                return;
            }
            if (_model == null || _state == RibbonState.None)
                return;

            _points[0] = _frame.WorldToMap(_model.BallWorld);
            for (int i = 0; i < RibbonModel.SampleCount; i++)
                _points[i + 1] = _frame.WorldToMap(_model.Sample(i).PosWorld);

            // Dark edge under the whole line, then the coloured core segment by segment.
            for (int i = 0; i < RibbonModel.SampleCount; i++)
                Line(vh, _points[i], _points[i + 1], EdgeWidth, Edge);
            bool stale = _state == RibbonState.Stale;
            for (int s = 0; s < _model.SegmentCount; s++)
            {
                RibbonSegment seg = _model.Segment(s);
                Color32 c = stale ? StaleColour : seg.Colour;
                if (!stale) c.a = 153;
                int from = s == 0 ? 0 : seg.From;
                for (int i = from; i <= seg.To; i++)
                    Line(vh, _points[i], _points[i + 1], CoreWidth, c);
            }

            if (stale)
                return;

            if (_showFlag && _model.FlagIndex >= 0)
            {
                Vector2 p = _points[_model.FlagIndex + 1];
                Vector2 dir = Direction(_model.FlagIndex + 1);
                Vector2 across = new Vector2(-dir.y, dir.x) * 7f;
                Line(vh, p - across, p + across, 2.5f, Tick);
            }

            if (_showCharge)
            {
                Vector2 p = _points[_model.ChargeIndex + 1];
                Disc(vh, p, 5.5f, Edge);
                if (_model.Overcharged)
                    Disc(vh, p, 4.5f, OverRed);
                Disc(vh, p, 3.2f, Tick);
            }
        }

        /// <summary>Tinted wedges from the ball to each full-power landing, and the outline joining them.</summary>
        private void PopulateFan(VertexHelper vh)
        {
            int n = _fan.Directions;
            if (_fanPoints.Length < n)
                _fanPoints = new Vector2[n];
            Vector2 centre = _frame.WorldToMap(_fan.BallWorld);
            for (int i = 0; i < n; i++)
                _fanPoints[i] = _frame.WorldToMap(_fan.OutlinePoint(i));
            for (int i = 0; i < n; i++)
            {
                Color32 c = _fan.WedgeColour(i);
                c.a = 51;
                int start = vh.currentVertCount;
                vh.AddVert(centre, c, Vector4.zero);
                vh.AddVert(_fanPoints[i], c, Vector4.zero);
                vh.AddVert(_fanPoints[(i + 1) % n], c, Vector4.zero);
                vh.AddTriangle(start, start + 1, start + 2);
            }
            for (int i = 0; i < n; i++)
            {
                Vector2 a = _fanPoints[i], b = _fanPoints[(i + 1) % n];
                Line(vh, a, b, 4.5f, Edge);
                Color32 c = _fan.WedgeColour(i);
                c.a = 178;
                Line(vh, a, b, 2.5f, c);
            }
        }

        private Vector2 Direction(int i)
        {
            Vector2 a = _points[Mathf.Max(0, i - 1)], b = _points[Mathf.Min(_points.Length - 1, i + 1)];
            Vector2 d = b - a;
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector2.up;
        }

        private static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color32 c)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f)
                return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            // Extend each piece a little so consecutive pieces overlap at the joins.
            Vector2 e = d.normalized * (width * 0.25f);
            int i = vh.currentVertCount;
            vh.AddVert(a - e - n, c, Vector4.zero);
            vh.AddVert(a - e + n, c, Vector4.zero);
            vh.AddVert(b + e + n, c, Vector4.zero);
            vh.AddVert(b + e - n, c, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        private static void Disc(VertexHelper vh, Vector2 centre, float radius, Color32 c)
        {
            const int sides = 12;
            int start = vh.currentVertCount;
            vh.AddVert(centre, c, Vector4.zero);
            for (int k = 0; k < sides; k++)
            {
                float a = k * Mathf.PI * 2f / sides;
                vh.AddVert(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, c, Vector4.zero);
            }
            for (int k = 0; k < sides; k++)
                vh.AddTriangle(start, start + 1 + k, start + 1 + (k + 1) % sides);
        }
    }
}
