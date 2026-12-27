using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal static readonly (double X, double Y, BulletColor Color)[] CampaignEmitters =
    [
        (.16 * Width, 7, new(255, 68, 76)), (.385 * Width, 7, new(255, 146, 54)),
        (.615 * Width, 7, new(255, 220, 62)), (.84 * Width, 7, new(92, 224, 104)),
        (.25 * Width, Height - 7, new(62, 220, 226)), (.50 * Width, Height - 7, new(78, 142, 255)),
        (.75 * Width, Height - 7, new(190, 104, 255)),
    ];

    internal sealed class CampaignState
    {
        public int Upper = 1, Lower = 1, Frame;
        public double Balance;
    }

    internal static void Campaign(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not CampaignState state)
            boss.ExtraPattern = state = new CampaignState();
        state.Frame = t;
        state.Balance = .5 - .5 * Math.Cos(t % 300 * Tau / 300);
        boss.MoveTo(Center + 16 * Math.Sin(t * .005), 116 + 6 * Math.Sin(t * .008));
        if (--state.Upper == 0)
        {
            CampaignGroup(manager, t, 0, 4, 1);
            state.Upper = (int)Math.Round(Mix(7, 24, state.Balance));
        }
        if (--state.Lower == 0)
        {
            CampaignGroup(manager, t, 4, 7, -1);
            state.Lower = (int)Math.Round(Mix(28, 7, state.Balance));
        }
    }

    private static void CampaignGroup(BulletManager manager, int t, int first, int last, int sign)
    {
        for (int i = first; i < last; i++)
        {
            var (x, y, color) = CampaignEmitters[i];
            double phase = (t + 1) * .0075 + i * .15;
            Shot(manager, x, y, sign * Down + Math.Sin(phase) * 1.05, 2 + .35 * t / 1800,
                BulletKind.Circle, 2.45, color, 600).TurnRate = .0075 * .42 * sign;
        }
    }
}
