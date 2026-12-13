using System;
using System.IO;
using NUnit.Framework;

namespace PinballRoguelite.Tests
{
    public sealed class AccountGrowthTests
    {
        [TestCase(1, 0)]
        [TestCase(2, 25)]
        [TestCase(5, 127)]
        [TestCase(10, 419)]
        [TestCase(15, 917)]
        [TestCase(20, 1684)]
        [TestCase(25, 2782)]
        [TestCase(30, 4274)]
        [TestCase(37, 7143)]
        public void IntegerExperienceCurveMatchesMilestones(int level, int xp)
        {
            Assert.That(AccountGrowth.XpAtLevel(level), Is.EqualTo(xp));
            Assert.That(AccountGrowth.LevelForXp(xp), Is.EqualTo(level));
            if (xp > 0) Assert.That(AccountGrowth.LevelForXp(xp - 1), Is.EqualTo(level - 1));
        }

        [Test]
        public void OldWalletMigratesAndAllThirtySixPointsCanBeSpentOnce()
        {
            string path = Path.Combine(Path.GetTempPath(), "growth-" + Guid.NewGuid() + ".json");
            try
            {
                File.WriteAllText(path, "{\"gold\":417,\"purchased\":[\"CARD_01\"],\"clearedTerritories\":[\"demon-castle\"],\"talents\":[{\"id\":\"attack\",\"rank\":3}]}");
                var catalog = V4CardCatalog.Load();
                var save = new V4CardCollection(catalog, path);
                Assert.That(save.AccountLevel, Is.EqualTo(1));
                Assert.That(save.AvailableSkillPoints, Is.Zero);
                Assert.That(save.TrySpendSkillPoint("SKILL_01"), Is.False);
                Assert.That(save.DebugAwardGrowthXp(25), Is.True);
                Assert.That(save.AvailableSkillPoints, Is.EqualTo(1));
                Assert.That(save.TrySpendSkillPoint("TALENT_02"), Is.False);
                Assert.That(save.TrySpendSkillPoint("TALENT_01"), Is.True);
                Assert.That(save.TrySpendSkillPoint("TALENT_01"), Is.False);
                Assert.That(save.DebugAwardGrowthXp(int.MaxValue), Is.True);
                Assert.That(save.AccountTotalXP, Is.EqualTo(7143));
                Assert.That(save.AvailableSkillPoints, Is.EqualTo(35));
                foreach (var node in AccountGrowth.Config.nodes)
                {
                    for (int i = save.GrowthRank(node.id); i < node.maxRank; i++)
                        Assert.That(save.TrySpendSkillPoint(node.id), Is.True, node.id);
                    Assert.That(save.TrySpendSkillPoint(node.id), Is.False, node.id);
                }

                var reload = new V4CardCollection(catalog, path);
                Assert.That(reload.AccountLevel, Is.EqualTo(37));
                Assert.That(reload.AvailableSkillPoints, Is.Zero);
                Assert.That(reload.Gold, Is.EqualTo(417));
                Assert.That(reload.IsUnlocked(Array.Find(catalog.cards, card => card.id == "CARD_01")), Is.True);
                Assert.That(reload.HasClearedTerritory("demon-castle"), Is.True);
                Assert.That(reload.TalentLevel("attack"), Is.EqualTo(3));
                Assert.That(reload.DebugRefundGrowthSkills(), Is.True);
                Assert.That(reload.AvailableSkillPoints, Is.EqualTo(36));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void FinalChapterRematchesAreBossBattlesWithoutChangingChapterEnd()
        {
            var chapter = BattleProgression.Chapters[4];
            for (int stage = 1; stage <= 5; stage++) Assert.That(chapter.LevelAt(stage).IsBossBattle, Is.True);
            Assert.That(BattleProgression.Chapters[0].LevelAt(3).IsBossBattle, Is.False);
        }
    }
}
