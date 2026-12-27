# C5 — Boss 与符卡容器

> 验收口径：符卡容器状态机（入场/开战延迟/非符/符卡切换/伤害钳制/超时击破/
> Last Spell/复活）三场景 2700 帧逐帧一致，546 发敌弹参数 0 偏差；
> 试玩场景里 Arachne 完整可打（立绘/血条/血环/符卡宣言横幅）。

## 1. 交付物

| 层 | 文件 | 内容 |
|---|---|---|
| Core | `src/Core/Boss/SpellCard.cs` | 符卡：阈值/end阈值/超时/时符/direct_next/定格计时 |
| Core | `src/Core/Boss/BossEntity.cs` | Boss 状态机全量 + 阶段血环计算 + 像素蒙板契约 |
| Core | `src/Core/Boss/BossSupport.cs` | NonSpellPattern 委托 + IBossMask 接口 |
| Core | `src/Core/Boss/CommonSpells.cs` | 4 张通用符卡（追踪雨/旋转六臂/十字大玉/箭弹网） |
| Core | `src/Core/Boss/ArachneSpells.cs` | 一面 Boss 的罠符「Luxurious Spool」 |
| Core | `src/Core/Boss/RandomSource.cs` | 可注入的随机源（对拍按脚本回放随机数） |
| Godot | `src/Godot/Rendering/BossSprites.cs` | 立绘缩放/横幅高度/BossMaskImage（alpha>127 位图） |
| Godot | `src/Godot/Bench/BossView.cs` | BossBody（立绘/入场闪烁/漂浮）+ BossHud（血条/血环/符卡名/宣言横幅） |
| 对拍 | `tools/parity_boss.py` + `--parity-boss` | 三场景采集与回放 |

## 2. 对拍场景

| 场景 | 覆盖 |
|---|---|
| `hp_flow` | 血阈值开符、伤害钳制、最短非符时长、Last Spell（时符超时击破） |
| `time_flow` | 时间触发开符、超时自动击破（扣剩余血量）、level-2 非符（扇形+环+刀弹） |
| `direct_next` | 结符后不插非符直接开下一张 |

每帧比对：阶段/血量/符卡索引/符卡计时/位置/存活/无敌/抗性/非符帧/横幅/血环预算 + 新生成弹。

结果：**血量偏差 0、位置偏差 0px、弹参数偏差 0**。
变异测试（开符免疫 60→30 帧）第 213 帧即抓到。

## 3. 移植时踩住的口径

1. **血量钳制是状态机的心脏**：非符期间压到本符阈值就停手（等开符），
   符卡期间压到「下一张符的阈值」就结符——所以 hp_flow 里符卡之间
   **没有非符间隙**是源版的真实行为，不是 bug。
2. **开符站稳**：Boss 没滑到 (288, 120) 前符卡计时暂停、弹幕不展开，
   超时 240 帧兜底吸附——防止边移动边放弹把弹幕压变形。
3. **开符 60 帧免疫** + 结符清屏 + 登场清屏（每实例一次）。
4. **Last Spell**：全部通常符打完后自动展开；时符型 hp=0（撑时长），
   常规型补 `last_spell_hp=3600`；被 Miss 强制结束时 Boss 视为击破。
5. **横幅计时在 draw 里推进**（不画就不走）——对拍因此不能比 banner 的自动关闭，
   C# 里也拆成 `TickBanner()` 由渲染层显式调，逻辑层不依赖绘制。
6. **随机弹幕的对拍**：monkey-patch `random.uniform` 导出 (a,b,v) 三元组，
   C# 端反解成 [0,1) 序列喂给 `RandomSource`，一条随机数都不许错位。
7. **Luxurious Spool 的绿环加弹两次**（源版 bug，重复 add）——照抄，
   少一半密度一眼就能看出来。
8. Boss 判定是**立绘剪影逐像素**（mask 阈值 alpha>127 + 子弹圆 mask 重叠），
   C# 用不透明包围盒先粗筛再逐像素；对拍场景走固定 take_damage，蒙板另有对拍项。

## 4. 试玩场景

`--demo-battle --demo-boss`：Arachne（hp2400，spell_by_hp_only，抗性 0.5），
血量打到 1/3 开「罠符 Luxurious Spool」。截图：
- `previews/m2/c5-boss1.png` —— 非符阶段（血条 + 血环 + 弹幕）
- `previews/m2/c5-boss2.png` —— 开符瞬间（648px 宣言立绘 + 符卡名居中淡出）

## 5. 已知欠账

- 血环的分段扇形绘制用了 Godot DrawArc 近似（源版按 RING_ARC_STEP=4° 分段填充）
- 符卡特殊背景（SpellBackground）未做——C# 里已留版本号钩子
- Soul String（织网符卡）等多状态符卡属 C6 逐张搬
- 复活演出（revive）已进状态机但对拍未覆盖专门场景
