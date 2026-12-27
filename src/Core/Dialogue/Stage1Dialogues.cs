using System.Collections.Generic;

namespace TouhouTransfered.Core.Dialogue;

/// <summary>
/// 一面的台词表，来自源版 src/stages/route_dialogues.py 的 ROUTE_DIALOGUES
/// （只取 stage1_boss_pre / stage1_boss_post 两段，四套自机各一份）。
/// 台词是剧情文本，逐字照抄；`P` 是自机标记，运行时解析成对应机体名。
/// </summary>
public static class Stage1Dialogues
{
    public static readonly Dictionary<string, Dictionary<string, (string Speaker, string Text)[]>> Table = new()
    {
        ["mage"] = new()
        {
            ["stage1_boss_pre"] = new (string Speaker, string Text)[]
            {
                ("P", "这么大的洞，怎么全是蜘蛛和蜘蛛网啊，真烦"),
                ("Arachne", "闯进人家的家，还嫌人家家脏乱，是不是太不道德了？"),
                ("P", "你是这里的主人吗？我真的觉得你们要打扫一下这里"),
                ("Arachne", "人类只要身处在非自己的舒适圈就会斤斤计较啊"),
                ("P", "你这家伙真应该多出去看看阳光"),
                ("Arachne", "我叫做 Arachne，是蜘蛛巢的第一领导"),
                ("Arachne", "欺负我的子民，还在我家里胡作非为，我得把你赶出去了！"),
            },
            ["stage1_boss_post"] = new (string Speaker, string Text)[]
            {
                ("P", "确实要出去了，衣服全是蜘蛛网……"),
            },
        },
        ["archer"] = new()
        {
            ["stage1_boss_pre"] = new (string Speaker, string Text)[]
            {
                ("P", "这么大的洞……全是蜘蛛网。真烦"),
                ("Arachne", "闯进人家的家，还嫌人家家脏乱，是不是太不道德了？"),
                ("P", "哦，你住这？那你该打扫了"),
                ("Arachne", "人类只要身处在非自己的舒适圈就会斤斤计较啊"),
                ("P", "话多。你该出去晒晒太阳"),
                ("Arachne", "我叫做 Arachne，是蜘蛛巢的第一领导"),
                ("Arachne", "欺负我的子民，还在我家里胡作非为，我得把你赶出去了！"),
            },
            ["stage1_boss_post"] = new (string Speaker, string Text)[]
            {
                ("P", "……行，我出去。衣服全是蜘蛛网"),
            },
        },
        ["tank"] = new()
        {
            ["stage1_boss_pre"] = new (string Speaker, string Text)[]
            {
                ("P", "好大的洞。全是蜘蛛网"),
                ("Arachne", "闯进人家的家，还嫌人家家脏乱，是不是太不道德了？"),
                ("P", "哦。没嫌的意思。就是……该打扫了"),
                ("Arachne", "人类只要身处在非自己的舒适圈就会斤斤计较啊"),
                ("P", "你们该出去晒晒太阳。晒着睡很舒服"),
                ("Arachne", "我叫做 Arachne，是蜘蛛巢的第一领导"),
                ("Arachne", "欺负我的子民，还在我家里胡作非为，我得把你赶出去了！"),
                ("P", "要打啊……行。快点打完"),
            },
            ["stage1_boss_post"] = new (string Speaker, string Text)[]
            {
                ("Arachne", "……你居然几乎没躲，全都硬接下来了？"),
                ("P", "嗯。躲很累"),
                ("Arachne", "……这是什么怪物"),
                ("P", "我出去了。衣服上全是蜘蛛网……好麻烦"),
            },
        },
        ["frozen_blaze"] = new()
        {
            ["stage1_boss_pre"] = new (string Speaker, string Text)[]
            {
                ("P", "这、这么大的洞……到处都是蜘蛛网……"),
                ("Arachne", "闯进人家的家，还嫌人家家脏乱，是不是太不道德了？"),
                ("P", "对、对不起！我不是嫌脏……只是，这里可以稍微打扫一下吗？"),
                ("Arachne", "人类只要身处在非自己的舒适圈就会斤斤计较啊"),
                ("P", "我、我只是觉得，你们应该多出去晒晒太阳……"),
                ("Arachne", "我叫做 Arachne，是蜘蛛巢的第一领导"),
                ("Arachne", "欺负我的子民，还在我家里胡作非为，我得把你赶出去了！"),
                ("P", "那个……我真的不是想欺负……"),
            },
            ["stage1_boss_post"] = new (string Speaker, string Text)[]
            {
                ("Arachne", "……我的网，被烤焦了一大片"),
                ("P", "对、对不起！是光环的缘故……"),
                ("P", "我、我这就出去……衣服上全是蜘蛛网……"),
            },
        },
    };
}
