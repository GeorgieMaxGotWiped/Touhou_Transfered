using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Game.Rendering;

internal partial class ExtraSpellView
{
    // 预计算单位八边形顶点（零每帧三角函数开销）与复用批渲染缓冲（2 次 DrawMultiline 替代数百次 DrawArc/DrawPolyline）
    private static readonly Vector2[] HiveOctagon = BuildUnitOctagon();
    private readonly List<Vector2> _hiveGhostPts = new(2048);
    private readonly List<Color> _hiveGhostCols = new(1024);
    private readonly List<Vector2> _hiveWarnPts = new(2048);

    private static Vector2[] BuildUnitOctagon()
    {
        var pts = new Vector2[8];
        for (int i = 0; i < 8; i++)
        {
            float a = i * (Mathf.Tau / 8f);
            pts[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }
        return pts;
    }

    private void DrawHiveMind(ExtraSpells.HiveMindState hive)
    {
        Color theme = Paint(hive.ThemeColor, 1f);
        Color sub = Paint(hive.SubColor, 1f);
        Color activeCol = hive.ActivePhase == 0 ? theme : sub;
        Color nextCol = hive.ActivePhase == 0 ? sub : theme;
        Vector2 core = new(hive.CorePos.X, hive.CorePos.Y);

        float spin = hive.Frame * 0.015f;
        float progress = hive.ToggleProgress;
        bool warn = hive.ToggleWarning;
        float warnT = hive.ToggleWarnProgress;

        // 1) 炼金星盘中枢法阵（五重炼金进度灯 + 红石灯亮/灭翻转节拍环）
        float outerR = 64f + (warn ? 4f * warnT : 0f);
        float innerR = outerR * 0.66f;
        DrawArc(core, outerR, 0, Mathf.Tau, 48, new Color(activeCol, 0.34f + 0.30f * warnT), 1.5f, false);
        DrawArc(core, innerR, 0, Mathf.Tau, 36, new Color(nextCol, 0.24f + 0.32f * warnT), 1.1f, false);

        // 内嵌炼金几何星阵（随五阶升级：三角 → 四角 → 五芒 → 六芒 → 八芒星）
        int starPts = hive.Round switch { 0 => 3, 1 => 4, 2 => 5, 3 => 6, _ => 8 };
        int starStep = starPts <= 4 ? 1 : starPts == 5 ? 2 : starPts == 6 ? 2 : 3;
        Color starCol = new(activeCol, 0.28f + 0.30f * warnT);
        for (int i = 0; i < starPts; i++)
        {
            float a0 = spin + i * Mathf.Tau / starPts;
            float a1 = spin + ((i + starStep) % starPts) * Mathf.Tau / starPts;
            Vector2 p0 = core + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * (outerR - 2f);
            Vector2 p1 = core + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * (outerR - 2f);
            DrawLine(p0, p1, starCol, 1.2f, false);
        }

        // 亮/灭翻转充能进度弧（满圈即触发全场 Lights-Out 同步翻转！）
        float startAng = -Mathf.Pi * 0.5f;
        Color arcCol = warn
            ? new Color(1f, 1f, 1f, 0.55f + 0.40f * warnT)
            : new Color(nextCol, 0.52f);
        DrawArc(core, outerR + 8f, startAng, startAng + Mathf.Tau * progress, 36,
            arcCol, warn ? 2.6f : 1.8f, false);

        // 外环五枚「炼金红石灯」节点（依次点亮对应 Chaos / Albedo / Citrinitas / Rubedo / Magnum Opus）
        for (int i = 0; i < 5; i++)
        {
            float a = -Mathf.Pi * 0.5f + i * Mathf.Tau / 5f;
            Vector2 lp = core + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (outerR + 18f);
            bool lit = i <= hive.Round;
            bool current = i == hive.Round;
            float lr = current ? 6.5f : 4.8f;
            if (lit)
                DrawCircle(lp, lr * 0.72f, new Color(current ? activeCol : theme, current ? 0.85f : 0.45f));
            DrawArc(lp, lr, 0, Mathf.Tau, 12,
                new Color(lit ? theme : new Color(0.6f, 0.65f, 0.8f), lit ? 0.90f : 0.30f), 1.3f, false);
        }

        // 2) 亮/灭翻转扩散波纹
        foreach (var wave in hive.Waves)
        {
            float t = wave.Age / (float)Math.Max(1, wave.MaxAge);
            float fade = 1f - t;
            float ease = 1f - fade * fade;
            float r = Mathf.Lerp(24f, wave.MaxRadius, ease);
            Vector2 p = new(wave.Center.X, wave.Center.Y);
            DrawArc(p, r, 0, Mathf.Tau, 48, Paint(wave.Color, fade * 0.58f), 2.0f, false);
            DrawArc(p, r * 0.90f, 0, Mathf.Tau, 36, new Color(1f, 1f, 1f, fade * 0.34f), 1.1f, false);
        }

        // 3) 灭态虚影预告弹 —— 整批合批为最多 2 次 DrawMultiline/DrawMultilineColors，彻底消除逐弹 DrawArc/DrawPolyline 掉帧！
        if (hive.DimGhosts.Count == 0)
            return;

        _hiveGhostPts.Clear();
        _hiveGhostCols.Clear();
        _hiveWarnPts.Clear();

        float ghostAlpha = warn ? (0.30f + 0.46f * warnT) : 0.24f;
        float pulse = warn ? (0.78f + 0.22f * Mathf.Sin(warnT * 42f)) : 1f;
        float alpha = ghostAlpha * pulse;
        float lockDiamondR = Mathf.Lerp(13f, 5.5f, warnT);

        foreach (var ghost in hive.DimGhosts)
        {
            float px = ghost.Pos.X;
            float py = ghost.Pos.Y;
            if (px < -24f || px > Width + 24f || py < -24f || py > Height + 24f)
                continue;

            Vector2 p = new(px, py);
            Color c = Paint(ghost.Color, alpha);
            if (ghost.Kind == BulletKind.Circle)
            {
                float r = Math.Max(5.5f, ghost.Radius * 0.95f);
                AppendOctagon(_hiveGhostPts, _hiveGhostCols, p, r, c);
                if (warn)
                    AppendOctagon(_hiveWarnPts, null, p, Mathf.Lerp(r * 2.1f, r, warnT), default);
            }
            else
            {
                float ang = (float)ghost.Angle;
                Vector2 fwd = new(Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 side = new(-fwd.Y, fwd.X);
                float len = Math.Clamp(ghost.Radius * 1.45f, 7.5f, 12f);
                float wid = len * 0.46f;

                Vector2 tip = p + fwd * len;
                Vector2 right = p + side * wid;
                Vector2 tail = p - fwd * (len * 0.72f);
                Vector2 left = p - side * wid;

                _hiveGhostPts.Add(tip); _hiveGhostPts.Add(right); _hiveGhostCols.Add(c);
                _hiveGhostPts.Add(right); _hiveGhostPts.Add(tail); _hiveGhostCols.Add(c);
                _hiveGhostPts.Add(tail); _hiveGhostPts.Add(left); _hiveGhostCols.Add(c);
                _hiveGhostPts.Add(left); _hiveGhostPts.Add(tip); _hiveGhostCols.Add(c);

                if (warn)
                    AppendOctagon(_hiveWarnPts, null, p, lockDiamondR, default);
            }
        }

        if (_hiveGhostPts.Count > 0)
            DrawMultilineColors(_hiveGhostPts.ToArray(), _hiveGhostCols.ToArray(), warn ? 1.55f : 1.15f, false);

        if (_hiveWarnPts.Count > 0)
            DrawMultiline(_hiveWarnPts.ToArray(), new Color(1f, 1f, 1f, 0.24f + 0.50f * warnT), 1.05f, false);
    }

    private static void AppendOctagon(List<Vector2> pts, List<Color>? cols, Vector2 center, float radius, Color color)
    {
        for (int i = 0; i < 8; i++)
        {
            pts.Add(center + HiveOctagon[i] * radius);
            pts.Add(center + HiveOctagon[(i + 1) & 7] * radius);
            cols?.Add(color);
        }
    }
}
