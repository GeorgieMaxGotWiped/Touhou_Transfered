using System;
using System.Collections.Generic;

namespace TouhouTransfered.Core.Dialogue;

public enum DialogueExpression { Normal, Angry, Surprised, Smug, Defeated }

internal static class DialogueExpressions
{
    // 按角色匹配台词片段，同一句在不同自机路线中沿用表情。
    private static readonly Dictionary<string, (string Text, DialogueExpression Expression)[]> Cues = new()
    {
        ["Arachne"] =
        [
            ("还嫌人家家脏乱", DialogueExpression.Angry),
            ("欺负我的子民", DialogueExpression.Angry),
        ],
        ["End Stone Protector"] =
        [
            ("不准你继续", DialogueExpression.Angry),
            ("把你扔出去", DialogueExpression.Angry),
        ],
        ["Ender Dragon"] =
        [
            ("免费劳动力", DialogueExpression.Angry),
            ("吾欣赏汝的傲慢", DialogueExpression.Smug),
        ],
        ["The Watcher"] =
        [
            ("爽快，如果输了", DialogueExpression.Smug),
            ("顶级收藏", DialogueExpression.Smug),
            ("秘密～", DialogueExpression.Smug),
            ("第一位，我最博学的教授", DialogueExpression.Smug),
            ("我的 Thorn，漂亮吧", DialogueExpression.Smug),
            ("你很快就知道了", DialogueExpression.Smug),
            ("三个都输了", DialogueExpression.Defeated),
            ("收藏被你打光了", DialogueExpression.Defeated),
        ],
        ["Bonzo"] =
        [
            ("真的有观众", DialogueExpression.Surprised),
            ("你还能站着看完", DialogueExpression.Smug),
            ("被、被打败了", DialogueExpression.Defeated),
            ("骗你的", DialogueExpression.Smug),
            ("第二条命", DialogueExpression.Smug),
            ("我会好好记住这句话", DialogueExpression.Surprised),
        ],
        ["Scarf"] =
        [
            ("别碰！", DialogueExpression.Angry),
            ("考试期间不许", DialogueExpression.Angry),
            ("班级第一名", DialogueExpression.Smug),
            ("真、真的吗", DialogueExpression.Surprised),
        ],
        ["Sadan"] =
        [
            ("没有冒险者能越过", DialogueExpression.Smug),
            ("我还在决斗里打败过", DialogueExpression.Smug),
            ("不许追问", DialogueExpression.Angry),
            ("都没能拦住你", DialogueExpression.Surprised),
            ("什么？才一只就倒了", DialogueExpression.Surprised),
            ("莽撞的人类", DialogueExpression.Angry),
            ("够了！我的巨人们", DialogueExpression.Angry),
        ],
        ["Maxor"] =
        [
            ("哪里有个蚂蚁", DialogueExpression.Smug),
            ("竟然有人类能到这里", DialogueExpression.Surprised),
            ("把你轰成灰", DialogueExpression.Angry),
        ],
        ["Storm"] =
        [
            ("为什么人类能出现在这里", DialogueExpression.Surprised),
            ("被说成蠕虫", DialogueExpression.Angry),
        ],
        ["Goldor"] =
        [
            ("不准碰这些终端", DialogueExpression.Angry),
            ("别碰！这些终端", DialogueExpression.Angry),
            ("我什么都没说", DialogueExpression.Surprised),
            ("瞧不起我 Goldor", DialogueExpression.Angry),
        ],
        ["Necron"] =
        [
            ("是我的盔甲？", DialogueExpression.Surprised),
            ("你被她利用了", DialogueExpression.Smug),
            ("我没说是，也没说不是", DialogueExpression.Smug),
            ("葬身在傲慢", DialogueExpression.Angry),
            ("唔……呜哇", DialogueExpression.Defeated),
            ("连我也不听了", DialogueExpression.Defeated),
        ],
        ["Kaeman"] =
        [
            ("可是我亲手做的", DialogueExpression.Smug),
            ("不知天高地厚", DialogueExpression.Smug),
            ("所以才丢脸", DialogueExpression.Defeated),
        ],
        ["Wizardman"] =
        [
            ("站住！你是哪个次元来的", DialogueExpression.Surprised),
            ("废话少说", DialogueExpression.Angry),
        ],
        ["Barry"] =
        [
            ("谁？！又是来抱怨的吗", DialogueExpression.Surprised),
            ("通货膨胀的元凶", DialogueExpression.Angry),
            ("让所有人看看，我也是有本事的", DialogueExpression.Smug),
            ("到底是谁干的", DialogueExpression.Surprised),
        ],
    };

    internal static DialogueExpression? ForLine(string speaker, string text)
    {
        if (Cues.TryGetValue(speaker, out var cues))
            foreach (var (fragment, expression) in cues)
                if (text.Contains(fragment, StringComparison.Ordinal))
                    return expression;

        return null;
    }
}
