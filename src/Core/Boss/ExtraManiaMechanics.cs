using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal enum ManiaResult { None, Obeyed, Disobeyed, Shattered, Ruptured }

    internal sealed partial class ManiaState
    {
        internal const int ImpelDuration = 120, IchorDuration = 220;
        private const double ImpelDistance = 32;
        private readonly List<BulletEntity> _ichorClaws = [];
        private int _impelCount, _ichorSide = -1, _ichorDeadline, _impelDeadline, _resultUntil;
        private double _impelStartY;
        internal int Frame { get; private set; }
        internal int ImpelDirection { get; private set; }
        internal int ImpelRemaining => _impelDeadline - Frame;
        internal double ImpelProgress { get; private set; }
        internal BulletEntity? Ichor { get; private set; }
        internal bool IchorPushed { get; private set; }
        internal double IchorTargetX => Center + _ichorSide * 110;
        internal int IchorRemaining => _ichorDeadline - Frame;
        internal ManiaResult Result { get; private set; }

        private void BeginImpel(int t, double playerY)
        {
            int direction = _impelCount++ % 2 == 0 ? -1 : 1;
            double targetY = playerY + direction * ImpelDistance;
            if (targetY < PlayerState.PlayTop + 8 || targetY > PlayerState.PlayBottom - 8)
                direction = -direction;
            ImpelDirection = direction;
            _impelStartY = playerY;
            _impelDeadline = t + ImpelDuration;
            ImpelProgress = 0;
        }

        private void SpawnIchor(BulletManager manager, int t)
        {
            _ichorSide = -_ichorSide;
            _ichorDeadline = t + IchorDuration;
            IchorPushed = false;
            var clot = BulletEntity.CreateAngle(Center, HubY + 184, 0, 0, BulletKind.Big,
                8, Blood, IchorDuration + 2);
            clot.Harmless = true;
            manager.AddEnemyBullet(clot);
            Ichor = clot;
        }

        // Called before shots are resolved against Barry. Piercing shots can
        // still reach him; a single normal hit sends the clot down its track.
        internal void ResolveIchorShots(BulletManager manager)
        {
            if (Ichor is not { Alive: true, CancelTimer: 0 } clot || IchorPushed) return;
            foreach (var shot in manager.PlayerBullets)
            {
                if (!shot.Alive || shot.CancelTimer > 0 || !CollisionSystem.TouchesOrb(shot, clot, 17)
                    || !shot.TryHit(clot)) continue;
                IchorPushed = true;
                break;
            }
        }

        private void AdvanceMechanics(BulletManager manager, int t, double playerY)
        {
            Frame = t;
            if (t >= _resultUntil) Result = ManiaResult.None;
            if (ImpelDirection != 0)
            {
                ImpelProgress = Math.Clamp((playerY - _impelStartY) * ImpelDirection / ImpelDistance, 0, 1);
                if (ImpelProgress >= 1 || t >= _impelDeadline)
                {
                    bool obeyed = ImpelProgress >= 1;
                    ImpelDirection = 0;
                    if (!obeyed) PenaltyFans(manager, Center, HubY, 5);
                    ShowResult(obeyed ? ManiaResult.Obeyed : ManiaResult.Disobeyed);
                }
            }

            if (Ichor is not { } clot) return;
            if (IchorPushed)
                clot.X += Math.Clamp(IchorTargetX - clot.X, -4.5, 4.5);
            foreach (var needle in _ichorClaws)
            {
                if (!needle.Alive || needle.CancelTimer != 0 ||
                    !BulletManager.HitsPlayer(needle, clot.X, clot.Y, 16)) continue;
                manager.BurstCancelBullets(clot.X, clot.Y, 112, Silver);
                ShowResult(ManiaResult.Shattered);
                RemoveIchor();
                return;
            }
            if (t >= _ichorDeadline)
            {
                PenaltyFans(manager, clot.X, clot.Y, 8);
                ShowResult(ManiaResult.Ruptured);
                RemoveIchor();
            }
        }

        private static void PenaltyFans(BulletManager manager, double x, double y, int count)
        {
            for (int side = -1; side <= 1; side += 2)
                Fan(manager, x, y, Down + side * .59, count, .42, 2.9, BulletKind.Rice, 3, Blood);
        }

        private void ShowResult(ManiaResult result)
        {
            Result = result;
            _resultUntil = Frame + 48;
        }

        internal void RemoveIchor()
        {
            if (Ichor != null) Ichor.Alive = false;
            Ichor = null;
            _ichorClaws.Clear();
        }
    }
}
