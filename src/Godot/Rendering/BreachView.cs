using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

internal partial class ExtraSpellView
{
    private static readonly float[] BreachRows = [-.53f, -.43f, -.34f, -.23f, -.13f, -.02f, .09f, .19f, .29f, .40f, .55f];
    private static readonly float[] BreachLeft = [0, -.12f, -.09f, -.35f, -.27f, -.55f, -.34f, -.60f, -.50f, -.17f, 0];
    private static readonly float[] BreachRight = [0, .09f, .25f, .12f, .43f, .33f, .63f, .32f, .50f, .28f, 0];
    private static readonly Color[] BreachMotes =
    [
        Color.Color8(255, 211, 113), Color.Color8(142, 245, 171),
        Color.Color8(123, 204, 255), Color.Color8(255, 112, 149), Color.Color8(216, 155, 255),
    ];
    private static readonly Color BreachHalo = Color.Color8(120, 53, 232);
    private static readonly Color BreachEdge = Color.Color8(207, 151, 255);
    private static readonly Color BreachCore = Color.Color8(244, 226, 255);
    private readonly Vector2[] _breachLeftEdge = new Vector2[BreachRows.Length];
    private readonly Vector2[] _breachRightEdge = new Vector2[BreachRows.Length];
    private readonly Vector2[] _breachInterior = new Vector2[2 * BreachRows.Length - 2];
    private readonly Vector2[] _breachVinePts = new Vector2[17];
    private readonly Vector2[] _breachQuad = new Vector2[4];
    private readonly Vector2[] _breachTri = new Vector2[3];
    private readonly List<Vector2> _breachGlowPts = new(512);
    private readonly List<Color> _breachGlowCols = new(256);
    private readonly List<Vector2> _breachThinPts = new(1024);
    private readonly List<Color> _breachThinCols = new(512);
    private GifClip? _breachFireworkGif;
    private bool _breachFireworkLoaded;

    private static Vector2 BreachPoint(ExtraSpells.BreachPose pose, double across, double along)
    {
        var (x, y) = pose.Point(across, along);
        return new((float)x, (float)y);
    }

    private void AddBreachGlow(Vector2 a, Vector2 b, Color col)
    {
        _breachGlowPts.Add(a);
        _breachGlowPts.Add(b);
        _breachGlowCols.Add(col);
    }

    private void AddBreachThin(Vector2 a, Vector2 b, Color col)
    {
        _breachThinPts.Add(a);
        _breachThinPts.Add(b);
        _breachThinCols.Add(col);
    }

    private void DrawBreach(BossEntity boss, ExtraSpells.BreachState state)
    {
        var pose = state.Pose;
        if (pose.Width < 1 || pose.Length < 1)
            return;

        _breachGlowPts.Clear();
        _breachGlowCols.Clear();
        _breachThinPts.Clear();
        _breachThinCols.Clear();

        float length = (float)pose.Length, width = (float)pose.Width;
        int frame = state.Frame;
        float presence = Mathf.Min(1, length / 56);
        float pressure = 1 - Mathf.Clamp((width / Width - .025f) / .155f, 0, 1);
        float shimmer = .84f + .16f * Mathf.Sin(frame * (.075f + .11f * pressure));

        // During the 10-card memory sequence, tint the rift aura subtly toward the active spellcard theme.
        Color haloColor = BreachHalo;
        Color edgeColor = BreachEdge;
        if (state.ActiveMemoryIndex >= 0)
        {
            var meta = ExtraSpells.BreachMemories[state.ActiveMemoryIndex];
            float blend = .55f * Mathf.Clamp(state.ActiveMemoryAge / 10f, 0, 1);
            haloColor = haloColor.Lerp(Paint(meta.Color, 1), blend);
            edgeColor = edgeColor.Lerp(Paint(meta.Accent, 1), blend * .72f);
        }

        var body = new Vector2((float)boss.X, (float)boss.Y);
        DrawCircle(body, Height * .12f, new Color(haloColor, presence * .095f), true, -1, false);
        DrawArc(body, Height * .115f, frame * .014f, frame * .014f + 3.6f, 32,
            new Color(edgeColor, presence * .40f), 1.3f, false);
        DrawArc(body, Height * .108f, -frame * .009f, -frame * .009f + 3.2f, 32,
            new Color(haloColor, presence * .60f), 2f, false);

        float riftJitter = state.CollapseShake * state.CollapseShake * 3.4f;
        Vector2 jitterOffset = riftJitter > .05f
            ? new Vector2(Mathf.Sin(frame * 2.3f) * riftJitter, Mathf.Cos(frame * 2.7f) * riftJitter)
            : Vector2.Zero;
        for (int i = 0; i < BreachRows.Length; i++)
        {
            float row = BreachRows[i];
            float flicker = i is 0 or 8 or 10 ? 0 : Mathf.Sin(i * 2.41f + frame * .062f) * .035f;
            var left = BreachPoint(pose, width * (BreachLeft[i] + flicker), length * row) + jitterOffset;
            var right = BreachPoint(pose, width * (BreachRight[i] - flicker), length * row) + jitterOffset;
            _breachLeftEdge[i] = _breachInterior[i] = left;
            _breachRightEdge[i] = right;
            if (i > 0 && i < BreachRows.Length - 1)
                _breachInterior[_breachInterior.Length - i] = right;
        }

        Color veinGlow = new(haloColor, presence * .36f);
        Color veinCore = new(edgeColor, presence * .56f * shimmer);
        for (int side = -1; side <= 1; side += 2)
        {
            var edge = side < 0 ? _breachLeftEdge : _breachRightEdge;
            DrawPolyline(edge, new Color(haloColor, presence * .14f), 14 * presence, false);
            DrawPolyline(edge, new Color(haloColor, presence * .33f), 6 * presence, false);
            for (int branch = 0; branch < 4; branch++)
            {
                int row = 2 + branch * 2;
                float reach = (branch % 2 == 0 ? .35f : .64f) + .15f * pressure * shimmer;
                float dip = branch % 2 == 0 ? -.17f : .13f;
                var elbow = BreachPoint(pose, width * side * .71f, length * (BreachRows[row] + dip * .36f));
                var tip = BreachPoint(pose, width * side * (reach + .72f), length * (BreachRows[row] + dip));
                AddBreachGlow(edge[row], elbow, veinGlow);
                AddBreachGlow(elbow, tip, veinGlow);
                AddBreachThin(edge[row], elbow, veinCore);
                AddBreachThin(elbow, tip, veinCore);
            }
        }

        DrawColoredPolygon(_breachInterior, new Color(.032f, .012f, .064f, .95f));
        DrawPolyline(_breachLeftEdge, new Color(edgeColor, presence * shimmer), 1.7f, false);
        DrawPolyline(_breachRightEdge, new Color(BreachCore, presence * shimmer), 1.5f, false);

        DrawBreachMemoryEffects(state);
        QueueBreachCrown(pose, frame, presence, pressure);
        foreach (var column in state.Columns)
            DrawBreachColumn(column);

        // Finale freeze stillness ring & escalating collapse tremor arcs
        if (frame >= ExtraSpells.BreachCollapse && frame < ExtraSpells.BreachFlash)
        {
            Vector2 centerPt = BreachPoint(pose, 0, 0) + jitterOffset;
            if (frame < ExtraSpells.BreachShakeStart)
            {
                float ft = (frame - ExtraSpells.BreachCollapse) / (float)(ExtraSpells.BreachShakeStart - ExtraSpells.BreachCollapse);
                float r = Mathf.Lerp(175f, 44f, ft);
                DrawArc(centerPt, r, 0, Mathf.Tau, 36, new Color(BreachCore, (1f - ft * .45f) * .55f), 1.8f, false);
            }
            else if (state.CollapseShake > 0f)
            {
                float s = state.CollapseShake;
                DrawCircle(centerPt, 14f + 28f * s, new Color(BreachEdge, .16f + .26f * s), true, -1, false);
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.Tau / 8f + frame * .09f;
                    float outerR = Mathf.Lerp(120f, 34f, s) + 12f * Mathf.Sin(frame * 1.4f + k * 2.1f);
                    Vector2 p0 = centerPt + Vector2.FromAngle(a) * outerR;
                    Vector2 mid = centerPt + Vector2.FromAngle(a + .14f * Mathf.Sin(frame * 2.1f + k)) * (outerR * .52f);
                    Color arcCol = k % 2 == 0 ? new Color(BreachCore, .35f + .55f * s) : new Color(BreachEdge, .35f + .55f * s);
                    AddBreachThin(p0, mid, arcCol);
                    AddBreachThin(mid, centerPt, arcCol);
                }
            }
        }

        // Batch 32 sparkling rift motes as crisp crossed glints instead of 96 individual AA DrawCircle calls.
        float travel = Mathf.Clamp((ExtraSpells.BreachFlash - frame) / 22f, 0, 1);
        for (int i = 0; i < 32; i++)
        {
            float progress = (i * .618034f + frame * (.006f + i % 4 * .001f)) % 1;
            float fade = Mathf.Sin(progress * Mathf.Pi) * presence;
            if (fade <= .02f) continue;
            int side = i % 2 == 0 ? -1 : 1;
            float row = (i * .271828f % 1 - .5f) * length;
            float across = side * (width * (.25f + .60f * progress) + 20 * travel * progress);
            Vector2 p = BreachPoint(pose, across, row + progress * 14 * travel);
            Color color = BreachMotes[(i / 2) % BreachMotes.Length];
            float size = (1.6f + i % 3 * .65f) * travel;
            Color c = new(color, fade * .88f);
            AddBreachThin(p + new Vector2(-size, 0), p + new Vector2(size, 0), c);
            AddBreachThin(p + new Vector2(0, -size), p + new Vector2(0, size), c);
        }

        // Flush all batched glow & crisp lines in 2 draw calls total!
        if (_breachGlowPts.Count > 0)
            DrawMultilineColors(_breachGlowPts.ToArray(), _breachGlowCols.ToArray(), 5.5f, false);
        if (_breachThinPts.Count > 0)
            DrawMultilineColors(_breachThinPts.ToArray(), _breachThinCols.ToArray(), 1.45f, false);

        var warning = ExtraSpells.BreachWarning(frame);
        for (int side = -1; side <= 1; side += 2)
        {
            Color color = Paint(side < 0 ? ExtraSpells.BreachViolet : ExtraSpells.BreachBlue, 1);
            var origin = BreachPoint(pose, width * side / 2, length * .29);
            DrawCircle(origin, 9 * presence, new Color(color, presence * (.22f + .44f * warning.Strength)), true, -1, false);
            DrawCircle(origin, 3f * presence, new Color(BreachCore, presence * shimmer), true, -1, false);
            if (warning.Strength <= 0)
                continue;

            origin = BreachPoint(warning.Pose, warning.Pose.Width * side / 2, warning.Pose.Length * .29);
            float heading = (float)(side < 0 ? warning.Left : warning.Right);
            float spread = (float)warning.Spread;
            for (int strand = 0; strand < warning.Strands; strand++)
            {
                float angle = (float)ExtraSpells.BreachCrossHeading(warning.Pose, side, strand);
                var hue = strand == 0 ? ExtraSpells.BreachCrossColor : ExtraSpells.BreachAmber;
                DrawDashedLine(origin, origin + Vector2.FromAngle(angle) * (.22f * Height),
                    Paint(hue, warning.Strength * (strand == 0 ? .59f : .35f)), 1.6f, 8);
            }
            if (spread <= 0)
                continue;

            float reach = (.06f + .06f * warning.Strength) * Height;
            _breachTri[0] = origin;
            _breachTri[1] = origin + Vector2.FromAngle(heading - spread / 2) * reach;
            _breachTri[2] = origin + Vector2.FromAngle(heading + spread / 2) * reach;
            DrawColoredPolygon(_breachTri, new Color(color, warning.Strength * .11f));
            DrawLine(_breachTri[1], origin, new Color(color, warning.Strength * .58f), 1.4f, false);
            DrawLine(origin, _breachTri[2], new Color(color, warning.Strength * .58f), 1.4f, false);
        }
    }

    private void DrawBreachMemoryEffects(ExtraSpells.BreachState state)
    {
        int frame = state.Frame;
        Vector2 riftCenter = new(Center, Height * .22f);

        // 01. Riftwalker: gliding golden platform + REWIND expanding chrono ring
        if (state.RiftPlatformAlpha > 0f)
        {
            if (!_breachFireworkLoaded)
            {
                _breachFireworkLoaded = true;
                _breachFireworkGif = AssetLibrary.LoadGif("sprites/bullets/firework");
            }
            Vector2 p = new(state.RiftPlatformPos.X, state.RiftPlatformPos.Y);
            Color gold = Color.Color8(255, 204, 62, (byte)(state.RiftPlatformAlpha * 235));
            Texture2D? gifFrame = _breachFireworkGif?.FrameAt(frame * (1000.0 / 60));
            if (gifFrame != null)
                DrawTextureRect(gifFrame, new Rect2(p - new Vector2(10, 10), new Vector2(20, 20)), false, gold);
            else
                DrawCircle(p, 5.5f, gold, true, -1, false);
            DrawCircle(p, 13f, new Color(gold, .18f * state.RiftPlatformAlpha), true, -1, false);
        }
        if (state.RiftRewindFrame >= 0)
        {
            int rwAge = frame - state.RiftRewindFrame;
            if (rwAge is >= 0 and < 36)
            {
                float t = rwAge / 36f;
                float fade = 1f - t;
                float r = 28f + 290f * (1f - fade * fade);
                DrawArc(riftCenter, r, 0, Mathf.Tau, 40, Color.Color8(145, 215, 255, (byte)(fade * 175)), 2.2f, false);
                DrawArc(riftCenter, r * .84f, -t * 2.4f, -t * 2.4f + 4.4f, 32,
                    Color.Color8(178, 122, 255, (byte)(fade * 160)), 1.6f, false);
            }
        }

        // 02. Wyld Woods: twin pairs of glowing emerald vines
        if (state.VineAlpha > 0f)
        {
            Color glow = Color.Color8(116, 232, 118, (byte)(state.VineAlpha * 88));
            Color core = Color.Color8(210, 255, 175, (byte)(state.VineAlpha * 185));
            for (int v = 0; v < state.MemoryVineCount; v++)
            {
                float growth = v < 2 ? state.VineOuterGrowth : state.VineInnerGrowth;
                if (growth <= .02f) continue;
                for (int i = 0; i < _breachVinePts.Length; i++)
                {
                    double frac = (i / (double)(_breachVinePts.Length - 1)) * growth;
                    var (vx, vy) = state.SampleMemoryVine(v, frac);
                    _breachVinePts[i] = new((float)vx, (float)vy);
                }
                DrawPolyline(_breachVinePts, glow, 6f, false);
                DrawPolyline(_breachVinePts, core, 1.8f, false);
            }
        }

        // 03. Leech Supreme: lightweight non-AA concentric water ripples
        foreach (var ripple in state.LeechRipples)
        {
            Vector2 p = new((float)ripple.X, (float)ripple.Y);
            for (int ring = 0; ring < 3; ring++)
            {
                int delay = ring == 0 ? 0 : ring == 1 ? 9 : 19;
                int age = ripple.Age - delay;
                if (age is < 0 or >= 46) continue;
                float growth = ring == 0 ? 5.2f : ring == 1 ? 3.4f : 2.2f;
                float radius = (float)(ripple.Size * (7 + age * growth));
                float alpha = (1 - age / 46f) * ripple.Alpha / 255f;
                DrawArc(p, radius, 0, Mathf.Tau, 28, new Color(.84f, 1f, .93f, alpha), 3 - ring, false);
            }
        }

        // 04. Mirrorverse: batched side mirror panes + impact sparks
        if (state.MirrorAlpha > 0f)
        {
            float inset = (float)ExtraSpells.MirrorInset;
            Color cyan = Paint(ExtraSpells.MirrorCyan, .62f * state.MirrorAlpha);
            Color rose = Paint(ExtraSpells.MirrorRose, .62f * state.MirrorAlpha);
            QueueMirrorPane(inset, 1, cyan);
            QueueMirrorPane(Width - inset, -1, rose);
        }
        if (state.MirrorImpacts.Count > 0)
        {
            Color rose = Paint(ExtraSpells.MirrorRose, 1f);
            foreach (var impact in state.MirrorImpacts)
            {
                float age = (frame - impact.Frame) / (float)ExtraSpells.MirrorImpactFrames;
                Vector2 at = new((float)impact.X, (float)impact.Y);
                Vector2 ray = Vector2.FromAngle((float)impact.Angle);
                DrawArc(at, 4 + 11 * age, 0, Mathf.Tau, 18, new Color(rose, .62f * (1 - age)), 1.5f, false);
                AddBreachThin(at + ray * (4 + 14 * age), at + ray * (20 + 14 * age),
                    new Color(Colors.White, .82f * (1 - age)));
            }
        }

        // 05. Volt Harvest: batched conducting electric rails + terminal discharge warning
        foreach (var rail in state.VoltRails)
        {
            Color polarity = Paint(ExtraSpells.VoltPolarity(rail.Side), 1f);
            Color railGlow = new(polarity, .20f);
            Color railCore = new(polarity, .64f);
            for (int sideIdx = 0; sideIdx < 2; sideIdx++)
            {
                var track = sideIdx == 0 ? rail.LeftTrack : rail.RightTrack;
                if (track.Count == 0) continue;
                if (ExtraSpells.VoltConducts(track[0]))
                {
                    Vector2 term = new((float)track[0].X, (float)track[0].Y);
                    DrawCircle(term, 10, new Color(polarity, .22f), true, -1, false);
                    DrawArc(term, 10, 0, Mathf.Tau, 16, new Color(polarity, .82f), 1.5f, false);
                }
                for (int i = 1; i < track.Count; i++)
                {
                    BulletEntity from = track[i - 1], to = track[i];
                    if (!ExtraSpells.VoltConducts(from) || !ExtraSpells.VoltConducts(to)) continue;
                    Vector2 a = new((float)from.X, (float)from.Y);
                    Vector2 b = new((float)to.X, (float)to.Y);
                    AddBreachGlow(a, b, railGlow);
                    AddBreachThin(a, b, railCore);
                }
            }
            int untilSpark = rail.LaunchFrame + ExtraSpells.MemoryVoltRail.SparkAge - frame;
            if (untilSpark is >= -7 and <= ExtraSpells.MemoryVoltRail.SparkWarning)
            {
                Color gold = Paint(ExtraSpells.VoltGold, 1f);
                for (int wing = -1; wing <= 1; wing += 2)
                {
                    BulletEntity term = rail.Terminal(wing);
                    if (!ExtraSpells.VoltConducts(term)) continue;
                    Vector2 origin = new((float)term.X, (float)term.Y);
                    if (untilSpark <= 0)
                    {
                        float flash = -untilSpark / 7f;
                        DrawArc(origin, 14 + 12 * flash, 0, Mathf.Tau, 18, new Color(gold, .70f * (1 - flash)), 2.2f, false);
                    }
                    else
                    {
                        float charge = 1f - untilSpark / (float)ExtraSpells.MemoryVoltRail.SparkWarning;
                        DrawArc(origin, 15, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * charge, 18,
                            new Color(gold, .45f + .50f * charge), 1.8f, false);
                    }
                }
            }
        }

        // 06. Barry's Campaign: 7 glowing rainbow left/right emitters pulsing with opposing balance
        if (state.CampaignAlpha > 0f)
        {
            for (int i = 0; i < ExtraSpells.BreachCampaignEmitters.Length; i++)
            {
                var (x, y, tint) = ExtraSpells.BreachCampaignEmitters[i];
                Vector2 c = new((float)x, (float)y);
                float level = (float)(i < 4 ? 1 - state.CampaignBalance : state.CampaignBalance);
                float r = 5 + 1.5f * Mathf.Sin(frame * .12f + i * .72f);
                DrawCircle(c, r + 6, Paint(tint, (.16f + .18f * level) * state.CampaignAlpha), true, -1, false);
                DrawArc(c, r + 3, 0, Mathf.Tau, 16, Paint(tint, (.34f + .36f * level) * state.CampaignAlpha), 1.3f, false);
                DrawCircle(c, r - 2, Paint(tint, (.52f + .42f * level) * state.CampaignAlpha), true, -1, false);
            }
        }

        // 07. Living Stillness: Living Metal Snake blocks + flute rings
        EnsureStillnessAssets();
        foreach (var snake in state.CrystalSnakes)
        {
            bool frozen = frame >= snake.Freeze;
            Color lapis = snake.Far ? Color.Color8(92, 232, 232) : Color.Color8(116, 186, 255);
            for (int i = snake.Broken; i < snake.Scales.Length; i++)
            {
                BulletEntity scale = snake.Scales[i];
                if (!scale.Alive || scale.Harmless || scale.CancelTimer > 0 || scale.X < -15 || scale.X > Width + 15)
                    continue;
                Vector2 p = new((float)scale.X, (float)scale.Y);
                bool head = i == snake.Scales.Length - 1;
                Texture2D? segTex = frozen ? _snakeFrozenTex : _snakeLapisTex;
                if (segTex != null)
                {
                    float sz = head ? 24f : 17f;
                    DrawTextureRect(segTex, new Rect2(p - new Vector2(sz, sz) * 0.5f, new Vector2(sz, sz)), false, Colors.White);
                }
                else
                {
                    float glint = frozen ? .25f : .12f + .10f * Mathf.Sin(i * .55f - frame * .12f);
                    int untilBreak = snake.Crack + 2 * i - frame;
                    if (frozen) glint += .72f * Mathf.Clamp(1f - untilBreak / 16f, 0f, 1f);
                    Color face = lapis.Lerp(Colors.White, glint);
                    DrawCircle(p, head ? 9f : 6f, face, true, -1, false);
                }
            }
            int sinceFreeze = frame - snake.Freeze;
            if (sinceFreeze is >= 0 and < 26)
                DrawArc(riftCenter, 16 + 3.8f * sinceFreeze, 0, Mathf.Tau, 40,
                    new Color(.66f, .94f, 1f, .78f * (1f - sinceFreeze / 26f)), 1.7f, false);
        }

        // 08. Bacte's Pandemoglob: rotating 3-lobe organic halo
        if (state.BacteAlpha > 0f)
        {
            Vector2 hub = new(Center, 212f);
            Color jade = Color.Color8(75, 212, 131, (byte)(state.BacteAlpha * 135));
            Color seafoam = Color.Color8(74, 218, 220, (byte)(state.BacteAlpha * 95));
            DrawCircle(hub, 42f, new Color(jade, .14f * state.BacteAlpha), true, -1, false);
            for (int lobe = 0; lobe < 3; lobe++)
            {
                float a = (float)state.BacteAngle + lobe * Mathf.Tau / 3f;
                DrawArc(hub, 38f, a - .52f, a + .52f, 14, jade, 2.2f, false);
                DrawArc(hub, 52f, a - .30f, a + .30f, 12, seafoam, 1.4f, false);
            }
        }

        // 09. Riftstalker's Mania: crimson hub glow & twin claw warning lanes
        if (state.ManiaWarn > 0f)
        {
            Vector2 hub = new(Center, Height * .22f + 28f);
            DrawCircle(hub, 54f, new Color(.76f, .08f, .20f, .22f * state.ManiaWarn), true, -1, false);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 dir = Vector2.Down.Rotated(-side * (float)state.ManiaClawTilt);
                Vector2 start = hub + dir * 22f + new Vector2(dir.Y, -dir.X) * (11f * side);
                Vector2 end = start + dir * Height;
                DrawLine(start, end, new Color(.70f, .05f, .20f, .13f * state.ManiaWarn), 32f, false);
                DrawDashedLine(start, end, new Color(1f, .52f, .60f, .40f + .44f * state.ManiaWarn), 2f, 10f);
            }
        }

        // 10. Shen's Hive Mind: alchemical ring, toggle charge arc, waves & batched dim wireframe ghosts
        if (state.HiveAlpha > 0f)
        {
            Color theme = Paint(state.HiveActivePhase == 0
                ? ExtraSpells.HiveMindState.ChaosViolet : ExtraSpells.HiveMindState.AlbedoCyan, 1f);
            Color next = Paint(state.HiveActivePhase == 0
                ? ExtraSpells.HiveMindState.AlbedoCyan : ExtraSpells.HiveMindState.ChaosViolet, 1f);
            float r = 56f + 4f * state.HiveWarn;
            DrawArc(riftCenter, r, 0, Mathf.Tau, 32, new Color(theme, (.34f + .32f * state.HiveWarn) * state.HiveAlpha), 1.5f, false);
            if (state.HiveWarn > 0f)
            {
                float start = -Mathf.Pi * .5f;
                DrawArc(riftCenter, r + 8f, start, start + Mathf.Tau * state.HiveWarn, 28,
                    new Color(1f, 1f, 1f, (.48f + .48f * state.HiveWarn) * state.HiveAlpha), 2.4f, false);
            }
            else
            {
                DrawArc(riftCenter, r * .72f, frame * .03f, frame * .03f + 4.2f, 24,
                    new Color(next, .42f * state.HiveAlpha), 1.2f, false);
            }
        }
        foreach (var wave in state.HiveWaves)
        {
            float t = wave.Age / (float)Math.Max(1, wave.MaxAge);
            float fade = 1f - t;
            float r = Mathf.Lerp(24f, wave.MaxRadius, 1f - fade * fade);
            Vector2 p = new(wave.Center.X, wave.Center.Y);
            DrawArc(p, r, 0, Mathf.Tau, 36, Paint(wave.Color, fade * .62f), 2.1f, false);
            DrawArc(p, r * .90f, 0, Mathf.Tau, 28, new Color(1f, 1f, 1f, fade * .36f), 1.1f, false);
        }
        if (state.HiveGhosts.Count > 0)
        {
            _hiveGhostPts.Clear();
            _hiveGhostCols.Clear();
            _hiveWarnPts.Clear();
            bool warn = state.HiveWarn > 0f;
            float warnT = state.HiveWarn;
            float alpha = warn ? (.32f + .46f * warnT) * (.80f + .20f * Mathf.Sin(warnT * 38f)) : .28f;
            float lockR = Mathf.Lerp(12f, 5.2f, warnT);
            foreach (var ghost in state.HiveGhosts)
            {
                if (ghost.Pos.X < -24f || ghost.Pos.X > Width + 24f || ghost.Pos.Y < -24f || ghost.Pos.Y > Height + 24f)
                    continue;
                Vector2 p = new(ghost.Pos.X, ghost.Pos.Y);
                Color c = Paint(ghost.Color, alpha);
                if (ghost.Kind == BulletKind.Circle)
                {
                    float r = Math.Max(5.5f, ghost.Radius * .95f);
                    AppendOctagon(_hiveGhostPts, _hiveGhostCols, p, r, c);
                    if (warn) AppendOctagon(_hiveWarnPts, null, p, Mathf.Lerp(r * 2f, r, warnT), default);
                }
                else
                {
                    float ang = (float)ghost.Angle;
                    Vector2 fwd = new(Mathf.Cos(ang), Mathf.Sin(ang));
                    Vector2 side = new(-fwd.Y, fwd.X);
                    float len = Math.Clamp(ghost.Radius * 1.45f, 7.5f, 12f);
                    float wid = len * .46f;
                    Vector2 tip = p + fwd * len, right = p + side * wid;
                    Vector2 tail = p - fwd * (len * .72f), left = p - side * wid;
                    _hiveGhostPts.Add(tip); _hiveGhostPts.Add(right); _hiveGhostCols.Add(c);
                    _hiveGhostPts.Add(right); _hiveGhostPts.Add(tail); _hiveGhostCols.Add(c);
                    _hiveGhostPts.Add(tail); _hiveGhostPts.Add(left); _hiveGhostCols.Add(c);
                    _hiveGhostPts.Add(left); _hiveGhostPts.Add(tip); _hiveGhostCols.Add(c);
                    if (warn) AppendOctagon(_hiveWarnPts, null, p, lockR, default);
                }
            }
            if (_hiveGhostPts.Count > 0)
                DrawMultilineColors(_hiveGhostPts.ToArray(), _hiveGhostCols.ToArray(), warn ? 1.55f : 1.2f, false);
            if (_hiveWarnPts.Count > 0)
                DrawMultiline(_hiveWarnPts.ToArray(), new Color(1f, 1f, 1f, .24f + .52f * warnT), 1.05f, false);
        }
    }

    private void QueueMirrorPane(float x, int inward, Color color)
    {
        Vector2 top = new(x, 0), bottom = new(x, Height);
        AddBreachGlow(top, bottom, new Color(color, color.A * .24f));
        AddBreachThin(top, bottom, color);
        Color chevron = new(color, color.A * .45f);
        for (int y = 32; y < Height; y += 72)
        {
            Vector2 mid = new(x + inward * 8, y);
            AddBreachThin(new(x, y - 10), mid, chevron);
            AddBreachThin(mid, new(x, y + 10), chevron);
        }
    }

    private void DrawBreachColumn(ExtraSpells.BreachColumn column)
    {
        int launched = column.Age - column.HoldFrames;
        if (column.Age < ExtraSpells.BreachColumn.GatherFrames + 12)
            QueueBreachColumnPull(column);
        if (launched < 22)
            DrawBreachColumnGravityField(column, launched);

        if (launched is < 0 or >= 20) return;
        int pulseAge = launched % ExtraSpells.BreachColumn.ScatterInterval;
        float burst = 1f - pulseAge / (float)ExtraSpells.BreachColumn.ScatterInterval;
        var normal = Vector2.FromAngle((float)column.Direction - Mathf.Pi / 2);
        var forward = Vector2.FromAngle((float)column.Direction);
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 4; i++)
            {
                var (x, y) = column.ScatterPoint(i, side);
                var origin = new Vector2((float)x, (float)y);
                var tip = origin + normal * (side * (18 + pulseAge * 2.5f)) + forward * 10;
                Color color = Paint(ExtraSpells.BreachRainbowColor(i * 2 + (side > 0 ? 3 : 0)), .58f * burst);
                AddBreachThin(origin, tip, color);
            }
    }

    private void QueueBreachColumnPull(ExtraSpells.BreachColumn column)
    {
        float fade = Mathf.Clamp(1f - (column.Age - ExtraSpells.BreachColumn.GatherFrames) / 12f, 0f, 1f);
        if (fade <= 0f) return;
        int count = column.TrailCount;
        for (int i = 0; i < count; i++)
        {
            var (x, y) = column.TrailPoint(i, 0);
            var head = new Vector2((float)x, (float)y);
            var hue = column.TrailColor(i);
            for (int lag = 1; lag <= 4; lag++)
            {
                var (tx, ty) = column.TrailPoint(i, lag);
                var tail = new Vector2((float)tx, (float)ty);
                float alpha = Mathf.Min(1f, head.DistanceTo(tail) / 10f) * (5 - lag) / 4f * fade;
                if (alpha > .015f)
                    AddBreachThin(head, tail, Paint(hue, alpha * .34f));
                head = tail;
            }
        }
    }

    private void DrawBreachColumnGravityField(ExtraSpells.BreachColumn column, int launched)
    {
        // Lightweight ethereal gravity-well telegraph (batched arcs + soft non-AA axis glow & dashed rails).
        float appear = Mathf.Clamp(column.Age / 10f, 0f, 1f);
        float fade = launched < 0 ? 1f : Mathf.Clamp(1f - launched / 22f, 0f, 1f);
        float strength = appear * fade;
        if (strength <= .01f) return;

        float half = (float)ExtraSpells.BreachColumn.HalfWidth;
        float len = (float)ExtraSpells.BreachColumn.Length;
        var (topX, topY) = column.Point(0, 0);
        var (botX, botY) = column.Point(0, len * 1.18);
        Vector2 top = new((float)topX, (float)topY);
        Vector2 bot = new((float)botX, (float)botY);

        Color axisCol = Paint(ExtraSpells.BreachRainbowColor(column.Age / 7), strength * .14f);
        DrawLine(top, bot, axisCol, 24f, false);
        AddBreachThin(top, bot, new Color(BreachCore, strength * .24f));

        for (int side = -1; side <= 1; side += 2)
        {
            var (aX, aY) = column.Point(side * half, 12);
            var (bX, bY) = column.Point(side * half, len * 1.12);
            Color rail = Paint(ExtraSpells.BreachRainbowColor(column.Age / 6 + (side > 0 ? 3 : 0)), strength * .38f);
            DrawDashedLine(new((float)aX, (float)aY), new((float)bX, (float)bY), rail, 1.35f, 10f);
        }

        if (launched < 10)
        {
            float pullAlpha = strength * (launched < 0 ? 1f : 1f - launched / 10f);
            for (int band = 0; band < 5; band++)
            {
                double along = len * (.12 + band * .19);
                float phase = ((column.Age * .065f + band * .23f) % 1f);
                float inward = Mathf.Sin(phase * Mathf.Pi);
                for (int side = -1; side <= 1; side += 2)
                {
                    double outer = side * (half * (2.05 - 1.10 * phase));
                    double inner = side * (half * Math.Max(.18, 1.25 - 1.05 * phase));
                    var (ox, oy) = column.Point(outer, along - 28 * (1 - phase));
                    var (mx, my) = column.Point((outer + inner) * .5, along - 6 * (1 - phase));
                    var (ix, iy) = column.Point(inner, along + 16 * phase);
                    Color arcCol = Paint(ExtraSpells.BreachRainbowColor(band + (side > 0 ? 3 : 0)),
                        pullAlpha * inward * .36f);
                    Vector2 p0 = new((float)ox, (float)oy), p1 = new((float)mx, (float)my), p2 = new((float)ix, (float)iy);
                    AddBreachThin(p0, p1, arcCol);
                    AddBreachThin(p1, p2, arcCol);
                }
            }
        }
    }

    private void QueueBreachCrown(ExtraSpells.BreachPose pose, int frame, float presence, float pressure)
    {
        for (int age = 0; age < 10; age++)
        {
            int beat = ExtraSpells.BreachCurtainBeat(frame - age);
            if (beat < 0) continue;

            float strength = (1 - age / 10f) * presence;
            float contraction = Mathf.Clamp((ExtraSpells.BreachCollapse - frame) / 30f, 0, 1);
            Color color = Paint(ExtraSpells.BreachRainbowColor(beat / 2 + beat % 2 * 3), 1);
            Color glowCol = new(BreachHalo, strength * .31f);
            Color coreCol = new(color, strength * .55f);
            for (int side = -1; side <= 1; side += 2)
            {
                var root = BreachPoint(pose, side * pose.Width * .27, pose.Length * -.13);
                for (int branch = 0; branch < 3; branch++)
                {
                    float reach = Width * (.22f + .125f * branch) * contraction;
                    float f = (branch - 1) * 20;
                    float wave = 9 * Mathf.Sin(beat * .43f + branch * 1.83f);
                    var end = new Vector2(Center + side * reach, 6 + branch * 11 + wave);
                    var elbow = root.Lerp(end, .48f) + new Vector2(side * 15, -16 + f);
                    var mid = root.Lerp(elbow, .50f) + new Vector2(-side * 7, 9);
                    AddBreachGlow(root, mid, glowCol); AddBreachGlow(mid, elbow, glowCol); AddBreachGlow(elbow, end, glowCol);
                    AddBreachThin(root, mid, coreCol); AddBreachThin(mid, elbow, coreCol); AddBreachThin(elbow, end, coreCol);
                    DrawCircle(end, 2.5f + pressure * 2.6f, new Color(color, strength * .72f), true, -1, false);
                }
            }
            return;
        }
    }

    private void DrawBreachFlash(ExtraSpells.BreachState state)
    {
        // Sequential memory echo header + 10-card progress bar during the front half.
        int lastMemoryEnd = ExtraSpells.BreachMemoryStartFrame(ExtraSpells.BreachMemoryCount - 1)
            + ExtraSpells.BreachMemoryDisplaySpan;
        if (state.Frame >= ExtraSpells.BreachMemoryFirst && state.Frame < lastMemoryEnd)
        {
            int idx = state.ActiveMemoryIndex;
            if (idx >= 0)
            {
                int age = state.ActiveMemoryAge;
                float fadeIn = Mathf.Clamp(age / 8f, 0f, 1f);
                float fadeOut = Mathf.Clamp((ExtraSpells.BreachMemoryDisplaySpan - age) / 14f, 0f, 1f);
                float alpha = fadeIn * fadeOut;
                var meta = ExtraSpells.BreachMemories[idx];
                if (alpha > .03f)
                    DrawCallout(meta.Label, 52, Paint(meta.Accent, .92f * alpha), 15, FontService.Ui);
            }

            // Keep the 10-node progress bar steadily lit across the staggered gaps between cards.
            int latestStarted = Math.Clamp((state.Frame - ExtraSpells.BreachMemoryFirst) / ExtraSpells.BreachMemorySpacing,
                0, ExtraSpells.BreachMemoryCount - 1);
            float barFade = state.Frame > lastMemoryEnd - 16
                ? Mathf.Clamp((lastMemoryEnd - state.Frame) / 16f, 0f, 1f) : 1f;
            float startX = Center - (ExtraSpells.BreachMemoryCount - 1) * 7f;
            for (int i = 0; i < ExtraSpells.BreachMemoryCount; i++)
            {
                Vector2 pip = new(startX + i * 14f, 70f);
                Color col = Paint(ExtraSpells.BreachMemories[i].Color, 1f);
                if (i == idx)
                {
                    DrawCircle(pip, 3.6f, new Color(col, .95f * barFade), true, -1, false);
                    DrawArc(pip, 6.0f, 0, Mathf.Tau, 14, new Color(Colors.White, .65f * barFade), 1.2f, false);
                }
                else if (i <= latestStarted)
                {
                    DrawCircle(pip, 2.6f, new Color(col, .60f * barFade), true, -1, false);
                }
                else
                {
                    DrawCircle(pip, 2.0f, new Color(.65f, .68f, .80f, .24f * barFade), true, -1, false);
                }
            }
        }

        if (state.RiftRewindFrame >= 0)
        {
            int rwAge = state.Frame - state.RiftRewindFrame;
            if (rwAge is >= 0 and < 30)
            {
                float a = 1f - rwAge / 30f;
                DrawCallout("REWIND", 88, Color.Color8(145, 235, 255, (byte)(a * 225)), 18);
            }
        }

        int flashAge = state.Frame - ExtraSpells.BreachFlash;
        if (flashAge is < 0 or >= 32)
            return;

        float energy = flashAge <= 3 ? (flashAge + 1) / 4f : Mathf.Pow(1 - (flashAge - 3) / 29f, 2);
        var point = BreachPoint(state.Pose, 0, 0);
        DrawRect(new Rect2(0, 0, Width, Height), new Color(BreachCore, energy * .75f));
        DrawCircle(point, Height * (.032f + flashAge * .0025f), new Color(BreachEdge, .66f * energy), true, -1, false);
        DrawCircle(point, Height * (.014f + flashAge * .0010f), new Color(Colors.White, energy), true, -1, false);
        DrawArc(point, Height * (.025f + flashAge * .011f), 0, Mathf.Tau, 40, new Color(BreachCore, energy * .82f), 2.2f, false);

        // Single batched draw call for rainbow shatter sparks across the whole screen on burst.
        if (flashAge < 24 && state.BurstSparks.Count > 0)
        {
            _breachThinPts.Clear();
            _breachThinCols.Clear();
            float bt = flashAge / 24f;
            float fade = (1f - bt) * (1f - bt);
            float dist = 4f + 34f * (1f - (1f - bt) * (1f - bt));
            float len = 10f * (1f - bt * .65f);
            foreach (var spark in state.BurstSparks)
            {
                Vector2 origin = new(spark.X, spark.Y);
                Color col = Paint(spark.Color, fade * .92f);
                Color core = new(1f, 1f, 1f, fade * .78f);
                for (int ray = 0; ray < 3; ray++)
                {
                    float a = spark.Angle + (ray - 1) * 2.094f + bt * .25f;
                    Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
                    Vector2 head = origin + dir * dist;
                    Vector2 tail = head - dir * len;
                    AddBreachThin(tail, head, ray == 1 ? core : col);
                }
            }
            if (_breachThinPts.Count > 0)
                DrawMultilineColors(_breachThinPts.ToArray(), _breachThinCols.ToArray(), 1.65f, false);
        }
    }
}
