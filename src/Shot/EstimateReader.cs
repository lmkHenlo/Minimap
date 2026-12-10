using System;
using Unity.Collections;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// The only code that reads the game's landing estimate. It runs inside the power bar postfixes, right
    /// after the game finishes its job, and copies the 301 landings into the ribbon model.
    /// </summary>
    internal static class EstimateReader
    {
        internal static readonly RibbonModel Model = new RibbonModel();
        private static readonly ShotSample[] Buffer = new ShotSample[RibbonModel.SampleCount];
        private static bool _disabled;

        internal static void OnSetTerrainLayers()
        {
            if (_disabled || !Settings.ShowRibbon.Value)
                return;
            try
            {
                PlayerGolfer golfer = GameManager.LocalPlayerAsGolfer;
                GolfBall ball = golfer != null ? golfer.OwnBall : null;
                if (ball == null)
                    return;
                NativeArray<PlayerGolfer.SwingDistanceEstimation> estimate = GameAccess.EstimatedDistances();
                if (!estimate.IsCreated || estimate.Length < RibbonModel.SampleCount)
                    return;
                for (int i = 0; i < RibbonModel.SampleCount; i++)
                {
                    PlayerGolfer.SwingDistanceEstimation e = estimate[i];
                    ShotSample s = ShotSample.FromGame((int)e.layer, (int)e.levelHazard, (int)e.outOfBoundsHazard, e.isOutOfLevelBounds, e.isPotentialHazard);
                    s.PosWorld = new Vector2(e.worldPosition2d.x, e.worldPosition2d.y);
                    s.Distance = e.distance;
                    Buffer[i] = s;
                }
                Vector3 b = ball.transform.position;
                Model.Replace(Buffer, golfer.SwingPitch <= 0f, new Vector2(b.x, b.z), GameAccess.FlagRequiredSpeed(), Time.unscaledTime);
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        internal static void OnHide()
        {
            if (!_disabled)
                Model.MarkHidden(Time.unscaledTime);
        }

        internal static void OnSetNormalizedPower(float normalizedPower)
        {
            if (!_disabled)
                Model.SetCharge(normalizedPower, Time.unscaledTime);
        }

        private static void Disable(Exception e)
        {
            _disabled = true;
            Model.MarkHidden(Time.unscaledTime);
            Plugin.Log.LogError($"The shot line is turned off for this session: reading the game's estimate failed ({e.GetType().Name}: {e.Message}).");
        }
    }
}
