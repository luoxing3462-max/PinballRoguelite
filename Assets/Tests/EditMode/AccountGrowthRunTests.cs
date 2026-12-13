using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;

namespace PinballRoguelite.Tests
{
    public sealed class AccountGrowthRunTests
    {
        private static object Call(RunState run, string method, params object[] args) =>
            typeof(RunState).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(run, args);

        private static bool Flag(RunState run, string name) =>
            (bool)typeof(RunState).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(run);

        private static object Checkpoint(V4CardCollection wallet) =>
            typeof(V4CardCollection).GetProperty("RunCheckpoint", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(wallet);

        private static object Install(int slot, V4PegKind kind)
        {
            var type = typeof(RunState).Assembly.GetType("PinballRoguelite.V4CoreInstallation");
            var core = Activator.CreateInstance(type);
            type.GetField("slot").SetValue(core, slot);
            type.GetField("kind").SetValue(core, kind);
            return core;
        }

        [Test]
        public void CoreTalentsPersistAcrossCheckpointAndOnlyFinalBattleAllowsPreparation()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
                var run = new RunState();
                run.StartNewRun();
                Assert.That(wallet.DebugAwardGrowthXp(1684), Is.True);
                foreach (string talent in new[] { "TALENT_03", "TALENT_04", "TALENT_05" })
                    Assert.That(wallet.TrySpendSkillPoint(talent), Is.True);
                Assert.That(Call(run, "TryRerollCore", wallet), Is.True);
                wallet = new V4CardCollection(wallet.Catalog, path);
                run = new RunState();
                Assert.That(Call(run, "TryRestoreV4Checkpoint", Checkpoint(wallet), wallet.Catalog), Is.True);
                Assert.That(Call(run, "TryRerollCore", wallet), Is.False);
                Assert.That(Call(run, "AddV4Core", run.ActiveLevel, Install(0, V4PegKind.Explosion), wallet, 6), Is.True);
                for (int stage = 1; stage < 5; stage++)
                {
                    run.Effects.SetV4Ammo(5);
                    var level = run.ActiveLevel;
                    Assert.That(Flag(run, "PreparationPending"), Is.False);
                    Assert.That(Call(run, "FinishPreparation", wallet, 0, V4PegKind.Burn), Is.False);
                    Assert.That(Call(run, "OpenV4Victory", level, wallet), Is.True);
                    Assert.That(Call(run, "OpenV4Victory", level, wallet), Is.False);
                    Assert.That(Call(run, "AddV4Core", level, Install(stage, V4PegKind.Explosion), wallet, 6), Is.True);
                    Assert.That(run.Effects.V4Ammo, Is.EqualTo(8));
                    Assert.That(run.CompleteLevel(level), Is.True);
                }
                Assert.That(Flag(run, "PreparationPending"), Is.True);
                wallet = new V4CardCollection(wallet.Catalog, path);
                run = new RunState();
                Assert.That(Call(run, "TryRestoreV4Checkpoint", Checkpoint(wallet), wallet.Catalog), Is.True);
                Assert.That(Call(run, "FinishPreparation", wallet, 0, V4PegKind.Burn), Is.True);
                Assert.That(run.V4OpeningCore, Is.EqualTo(V4PegKind.Burn));
                Assert.That(Call(run, "FinishPreparation", wallet, 1, V4PegKind.Lightning), Is.False);
                Assert.That(Flag(run, "PreparationPending"), Is.False);
                Assert.That(Flag(run, "PreparationUsed"), Is.True);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void FifthChapterRematchPaysBossExperienceAndFixedBountyWithoutEndingRun()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
                Assert.That(wallet.DebugAwardGrowthXp(1684), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("SKILL_06"), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("SKILL_07"), Is.True);
                var chapter = BattleProgression.Chapters[4];
                var run = new RunState();
                Call(run, "StartNewRun", chapter);
                var level = run.ActiveLevel;
                Assert.That(Call(run, "AddV4Core", level, Install(0, V4PegKind.Explosion), wallet, 6), Is.True);
                Assert.That(Call(run, "TryRecordBattleGold", level, wallet, 0, 20, 0, BattleLevelType.Boss), Is.True);
                Assert.That(Call(run, "OpenV4Victory", level, wallet), Is.True);
                int fixedGold = chapter.goldRewards.ForResult(1, true);
                Assert.That(wallet.Gold, Is.EqualTo(20 + (fixedGold * 105 + 50) / 100));
                Assert.That(wallet.AccountTotalXP, Is.EqualTo(1684 + 25 + 40));
                Assert.That(Flag(run, "V4CoreRewardPending"), Is.True);
                Assert.That(wallet.IsEndlessUnlocked, Is.False);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void DefeatCreditsDefeatedEnemiesOnceAndLimitsUseCapacityAfterUpgrade()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
                Assert.That(wallet.DebugAwardGrowthXp(419), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("SKILL_03"), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("TALENT_03"), Is.True);
                var run = new RunState();
                run.StartNewRun();
                var level = run.ActiveLevel;
                Assert.That(Call(run, "AddV4Core", level, Install(0, V4PegKind.Explosion), wallet, 6), Is.True);
                Assert.That(Call(run, "TryRecordBattleGold", level, wallet, 0, 2, 0, BattleLevelType.Normal), Is.True);
                Assert.That(Call(run, "TryRecordBattleGold", level, wallet, 0, 2, 0, BattleLevelType.Normal), Is.False);
                Assert.That(Call(run, "CloseV4Defeat", level, wallet, true), Is.True);
                Assert.That(Call(run, "CloseV4Defeat", level, wallet, true), Is.False);
                Assert.That(wallet.AccountTotalXP, Is.EqualTo(422));

                run.StartNewRun();
                level = run.ActiveLevel;
                Assert.That(Call(run, "AddV4Core", level, Install(0, V4PegKind.Explosion), wallet, 6), Is.True);
                Assert.That(Call(run, "OpenV4Victory", level, wallet), Is.True);
                run.Effects.SetV4Ammo(5);
                Assert.That(Call(run, "AddV4Core", level, Install(1, V4PegKind.Burn), wallet, 6), Is.True);
                Assert.That(run.Effects.V4Ammo, Is.EqualTo(9));
            }
            finally { File.Delete(path); }
        }
    }
}
