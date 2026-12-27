using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

internal partial class ExtraSpellView
{
    private Texture2D? _snakeLapisTex;
    private Texture2D? _snakeFrozenTex;
    private Texture2D? _livingMetalHeartTex;
    private bool _stillnessAssetsLoaded;

    private void EnsureStillnessAssets()
    {
        if (_stillnessAssetsLoaded)
            return;
        _stillnessAssetsLoaded = true;
        _snakeLapisTex = AssetLibrary.Exists("sprites/skills/living_snake_lapis.png")
            ? AssetLibrary.LoadTexture("sprites/skills/living_snake_lapis.png") : null;
        _snakeFrozenTex = AssetLibrary.Exists("sprites/skills/living_snake_frozen.png")
            ? AssetLibrary.LoadTexture("sprites/skills/living_snake_frozen.png") : null;
        _livingMetalHeartTex = AssetLibrary.Exists("sprites/skills/living_metal_heart.png")
            ? AssetLibrary.LoadTexture("sprites/skills/living_metal_heart.png") : null;
    }

    private void DrawLivingStillness(BossEntity boss, ExtraSpells.StillnessState cave)
    {
        EnsureStillnessAssets();

        foreach (var snake in cave.Snakes)
        {
            Color lapis = snake.Far ? Color.Color8(92, 232, 232) : Color.Color8(116, 186, 255);
            bool frozen = cave.Frame >= snake.Freeze;
            for (int i = snake.Broken; i < snake.Scales.Length; i++)
            {
                var scale = snake.Scales[i];
                if (!scale.Alive || scale.Harmless || scale.CancelTimer > 0 || scale.X < -15 || scale.X > Width + 15)
                    continue;
                Vector2 p = new((float)scale.X, (float)scale.Y);
                bool head = i == snake.Scales.Length - 1;
                float glint = frozen ? .22f : .10f + .10f * Mathf.Sin(i * .56f - cave.Frame * .11f);
                int untilBreak = snake.Crack + snake.Interval * i - cave.Frame;
                if (frozen)
                    glint += .70f * Mathf.Clamp(1 - untilBreak / 23f, 0, 1);

                Texture2D? segTex = frozen ? _snakeFrozenTex : _snakeLapisTex;
                if (segTex != null)
                {
                    float sz = head ? 26f : 19f;
                    DrawTextureRect(segTex, new Rect2(p - new Vector2(sz, sz) * 0.5f, new Vector2(sz, sz)), false, Colors.White);
                }
                else
                {
                    Color tint = lapis.Lerp(Colors.White, glint);
                    DrawCircle(p, head ? 10f : 7f, tint, true, -1, true);
                }

                if (frozen && untilBreak is >= 0 and <= 12)
                    DrawArc(p, head ? 15f : 10f, 0, Mathf.Tau, 12, new Color(1f, 1f, 1f, 0.85f), 1.4f, true);
            }
        }

        int sinceFlute = cave.Frame - cave.Snakes[0].Freeze;
        if (sinceFlute is >= 0 and < 32)
            DrawArc(new((float)boss.X, (float)boss.Y), 14 + 3 * sinceFlute, 0, Mathf.Tau, 72,
                new Color(.66f, .94f, 1, .75f * (1 - sinceFlute / 32f)), 1.6f, true);

        if (cave.Frame < 1321 || cave.Snakes[0].Broken != cave.Snakes[0].Scales.Length)
            return;
        Vector2 center = new(ExtraSpells.MetalHeart.X, ExtraSpells.MetalHeart.Y);
        int pulseAge = cave.Frame - (cave.Frame >= ExtraSpells.SecondHeartbeat
            ? ExtraSpells.SecondHeartbeat : ExtraSpells.FirstHeartbeat);
        float beat = Mathf.Exp(-Mathf.Abs(pulseAge) / 10f);
        float size = 1 + beat * .36f;
        DrawCircle(center, 26 * size, new Color(.28f, .91f, 1, .14f + beat * .18f), true, -1, true);
        if (_livingMetalHeartTex != null)
        {
            float hs = 42f * size;
            DrawTextureRect(_livingMetalHeartTex, new Rect2(center - new Vector2(hs, hs) * 0.5f, new Vector2(hs, hs)), false, Colors.White);
        }
        else
        {
            DrawCircle(center, 16 * size, Color.Color8(94, 210, 238), true, -1, true);
        }
    }
}
