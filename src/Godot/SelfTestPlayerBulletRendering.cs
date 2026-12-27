using System;
using System.Linq;
using Godot;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Battle;

namespace TouhouTransfered.Game;

public static partial class SelfTest
{
    private static void TestPlayerBulletRendering(GameRoot root)
    {
        var view = new BattleView(root);
        int originalScale = root.Config.RenderScaleIndex;
        view.Attach();
        try
        {
            root.Config.RenderScaleIndex = 0;
            view.SetPlayer(PlayerCharacters.Get("archer"));
            var bullets = new BulletManager();
            BulletEntity arrow = PlayerShotEmitter.CreatePlayerBullet(100, 300, 0, -12);
            BulletEntity bat = PlayerShotEmitter.CreatePlayerBullet(200, 300, 0, -12);
            bat.SpritePath = "Bat.gif";
            bat.SpriteAngle = 0;
            bat.SpriteSize = 30;
            BulletEntity ray = PlayerShotEmitter.CreatePlayerBullet(300, 300, 0, -12);
            ray.SpritePath = "firework.gif";
            ray.SpriteSize = 14;
            ray.RayLength = 90;
            bullets.AddPlayerBullet(arrow);
            bullets.AddPlayerBullet(bat);
            bullets.AddPlayerBullet(ray);
            view.SyncBullets(bullets);

            Sprite2D arrowSprite = SpriteAt(100, 300);
            Sprite2D batSprite = SpriteAt(200, 300);
            Sprite2D raySprite = SpriteAt(300, 255);
            Check("自机弹按各自贴图角度转正，蝙蝠弹使用方形画布",
                Mathf.IsEqualApprox(arrowSprite.Rotation, -Mathf.Pi / 4) &&
                Mathf.IsZeroApprox(batSprite.Rotation) &&
                batSprite.Texture?.GetSize() == new Vector2(30, 30),
                $"箭旋转={arrowSprite.Rotation} 蝙蝠旋转={batSprite.Rotation} 尺寸={batSprite.Texture?.GetSize()}");

            using Image firework = raySprite.Texture.GetImage();
            Check("烟花射线保留像素轮廓及重叠边缘，并绘在常规自机弹下方",
                firework.GetSize() == new Vector2I(14, 90) &&
                firework.GetPixel(5, 0).A == 0 && firework.GetPixel(6, 0).A == 1 &&
                firework.GetPixel(4, 10).A == 1 &&
                raySprite.ZIndex < batSprite.ZIndex);

            root.Config.RenderScaleIndex = 2;
            view.SyncBullets(bullets);
            Check("渲染倍率切到 3x 时，已有的自机弹与射线保持逻辑尺寸",
                batSprite.Texture?.GetSize() == new Vector2(90, 90) &&
                raySprite.Texture?.GetSize() == new Vector2(42, 270) &&
                Mathf.IsEqualApprox(batSprite.Scale.X, 1f / 3f) &&
                Mathf.IsEqualApprox(raySprite.Scale.X, 1f / 3f),
                $"蝙蝠={batSprite.Texture?.GetSize()}@{batSprite.Scale} 射线={raySprite.Texture?.GetSize()}@{raySprite.Scale}");
        }
        finally
        {
            root.Config.RenderScaleIndex = originalScale;
            view.Detach();
        }

        Sprite2D SpriteAt(float x, float y) => view.Root!.GetChildren().OfType<Sprite2D>()
            .Single(sprite => sprite.Position.IsEqualApprox(new Vector2(x, y)));
    }

    private static void TestPlayerOptionsRendering(GameRoot root)
    {
        int missingBefore = AssetLibrary.MissingCount;
        int[] powers = { 0, 100, 200, 300, 400 };
        bool allLoaded = true;
        string failDetail = string.Empty;

        foreach (string key in PlayerCharacters.Keys)
        {
            foreach (int power in powers)
            {
                foreach (bool focused in new[] { false, true })
                {
                    foreach (PlayerOptionSlot slot in PlayerOptionLayout.Compute(new PlayerOptionInput
                    {
                        CharacterKey = key,
                        Power = power,
                        Focused = focused,
                        UseCharacterAbilities = true,
                    }))
                    {
                        if (!AssetLibrary.Exists(slot.SpritePath) ||
                            AssetLibrary.LoadTexture(slot.SpritePath) is not { } tex ||
                            tex.GetWidth() <= 0 || tex.GetHeight() <= 0)
                        {
                            allLoaded = false;
                            failDetail = $"{key} power={power} focused={focused} path={slot.SpritePath}";
                            break;
                        }
                    }
                    if (!allLoaded) break;
                }
                if (!allLoaded) break;
            }
            if (!allLoaded) break;
        }

        Check("四台自机的悬浮发弹物品贴图均可正常加载且无缺图",
            allLoaded && AssetLibrary.MissingCount == missingBefore,
            failDetail);

        var view = new BattleView(root);
        view.Attach();
        try
        {
            var player = new PlayerState(288, 590) { Power = 400 };
            int[] expectedCounts = { 5, 5, 6, 6 };
            bool countsMatch = true;
            for (int i = 0; i < PlayerCharacters.Keys.Length; i++)
            {
                string key = PlayerCharacters.Keys[i];
                view.SetPlayer(PlayerCharacters.Get(key));
                view.UpdatePlayer(player, 0, syncOptions: false);
                view.UpdatePlayerOptions(player, 0, new PlayerOptionInput
                {
                    CharacterKey = key,
                    Power = 400,
                    Focused = i % 2 == 1,
                    UseCharacterAbilities = true,
                });
                if (view.OptionSlotCount != expectedCounts[i])
                {
                    countsMatch = false;
                    failDetail = $"{key} got {view.OptionSlotCount}, want {expectedCounts[i]}";
                    break;
                }
            }

            // 切到低速不应改变 Sprite2D 子节点结构（options 由 PlayerOptionsView 绘制）
            int spriteCount = view.Root!.GetChildren().OfType<Sprite2D>().Count(s => !s.IsQueuedForDeletion());
            Check("BattleView 同步四自机发弹物品槽位数正确且不污染 Sprite2D 子节点",
                countsMatch && spriteCount == 2,
                $"{failDetail} spriteCount={spriteCount}");
        }
        finally
        {
            view.Detach();
        }
    }
}
