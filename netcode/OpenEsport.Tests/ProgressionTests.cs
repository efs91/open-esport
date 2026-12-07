using System;
using System.IO;
using System.Linq;
using OpenEsport.Accounts;
using OpenEsport.Core;
using Xunit;

namespace OpenEsport.Tests
{
	/// <summary>Niveaux et succès : XP d'une partie sur sa piste (mode × classique / légendes) et au niveau général, succès débloqués une seule fois.</summary>
	public class ProgressionTests : IDisposable
	{
		private readonly string _db = Path.Combine(Path.GetTempPath(), $"oe-progress-{Guid.NewGuid():N}.db");
		public void Dispose() { try { File.Delete(_db); } catch { } }

		[Theory]
		[InlineData(0, 0, 0, 1)]
		[InlineData(9, 9, 0, 1)]
		[InlineData(10, 10, 0, 2)]
		[InlineData(50, 50, 0, 3)]
		[InlineData(100, 100, 0, 4)]
		[InlineData(200, 200, 0, 5)]
		[InlineData(300, 300, 0, 6)]
		[InlineData(400, 400, 0, 7)]
		[InlineData(499, 499, 0, 7)]
		[InlineData(500, 500, 1, 7)]
		[InlineData(502, 2, 1, 3)]
		[InlineData(599, 99, 1, 3)]
		[InlineData(600, 100, 1, 4)]
		[InlineData(1000, 500, 2, 7)]
		[InlineData(1200, 200, 2, 5)]
		[InlineData(1500, 500, 3, 7)]
		[InlineData(2000, 500, 4, 7)]
		[InlineData(2500, 500, 5, 7)]
		[InlineData(2501, 500, 5, 7)]
		public void Level_Badge_Uses_The_Cycle_And_Color_Tier(int level, int displayLevel, int stars, int color)
		{
			var badge = BannerCatalog.LevelBadge(level);
			Assert.Equal(displayLevel, badge.DisplayLevel);
			Assert.Equal(stars, badge.Stars);
			Assert.Equal($"res://assets/ui/player_banners/levels/stars-{stars}-color-{color}.svg", badge.Icon);
		}

		[Fact]
		public void A_Match_Gives_Xp_To_Its_Track_And_Unlocks_Played_Then_Won_Achievements()
		{
			var store = new AccountStore(_db);
			var cfg = ProgressionConfig.Default();
			cfg.Achievements.Add(new AchievementDef { Id = "kills_any", Name = "3 éliminations", Mode = ProgressionConfig.AnyMode, Style = ProgressionConfig.AnyStyle, Goal = ProgressionConfig.GoalKills, Count = 3, Xp = 50 });
			store.Progression = () => cfg;
			long a = store.CreateAccount("joueur", new byte[] { 1 }, new byte[] { 1 }, 1), b = store.CreateAccount("autre", new byte[] { 1 }, new byte[] { 1 }, 1);
			MatchReport Match(string id, bool legends, int winner) => new MatchReport
			{
				MatchId = id, Mode = "tdm", TeamSize = 1, Legends = legends, WinnerTeam = winner, PlayerCount = 2,
				Players = { new PlayerResult { AccountId = a, Team = 0, Kills = 2, Seconds = 300 }, new PlayerResult { AccountId = b, Team = 1, Kills = 0, Seconds = 300 } },
			};

			Assert.True(store.ApplyMatch(Match("m1", true, 1)));                  // défaite, avec légendes
			var p = store.Progress(a);
			var track = p.Tracks.Single(t => t.Track == "tdm:legends");
			Assert.Equal(cfg.MatchXp(false, 2, 300) + 100, track.Xp);                 // (pas de dégâts dans ce rapport)               // la partie + « première partie »
			Assert.Equal(track.Xp, p.General.Xp);
			Assert.Equal(0, p.Tracks.Single(t => t.Track == "tdm:classic").Xp);
			Assert.NotEqual(0, p.Achievements.Single(x => x.Id == "tdm_legends_played").Unlocked);
			Assert.Equal(0, p.Achievements.Single(x => x.Id == "tdm_legends_won").Unlocked);
			Assert.Equal(0, p.Achievements.Single(x => x.Id == "tdm_classic_played").Unlocked);
			Assert.Equal(2, p.Achievements.Single(x => x.Id == "kills_any").Progress);

			Assert.False(store.ApplyMatch(Match("m1", true, 1)));                 // même partie : comptée une fois
			Assert.True(store.ApplyMatch(Match("m2", false, 0)));                 // victoire en classique : 4 éliminations au total
			p = store.Progress(a);
			Assert.NotEqual(0, p.Achievements.Single(x => x.Id == "tdm_classic_won").Unlocked);
			Assert.NotEqual(0, p.Achievements.Single(x => x.Id == "kills_any").Unlocked);
			Assert.Equal(p.Tracks.Sum(t => t.Xp), p.General.Xp);
			Assert.Equal(cfg.Levels.Of(p.General.Xp).level, p.General.Level);
			Assert.Equal(new[] { "tdm_legends_won" }, store.Progress(b).Achievements.Where(x => x.Id.EndsWith("_won") && x.Unlocked != 0).Select(x => x.Id));      // B a gagné la première partie seulement
		}

		[Fact]
		public void Match_Badges_Use_One_Match_Per_Mode_Across_Styles()
		{
			var store = new AccountStore(_db);
			long account = store.CreateAccount("joueur", new byte[] { 1 }, new byte[] { 1 }, 1);
			var original = ProgressionConfig.Default();
			original.Achievements.RemoveAll(a => a.Goal is ProgressionConfig.GoalMatchKills or ProgressionConfig.GoalMatchDamage);
			store.Progression = () => original;
			bool Match(string id, string mode, bool legends, int kills, long damage) => store.ApplyMatch(new MatchReport
			{
				MatchId = id, Mode = mode, TeamSize = 1, Legends = legends, PlayerCount = 2,
				Players = { new PlayerResult { AccountId = account, Kills = kills, Damage = damage } },
			});
			Assert.True(Match("before", "dm", false, 10, 1000));
			store.Progression = ProgressionConfig.Default;
			AchievementView Badge(string id) => store.Progress(account).Achievements.Single(a => a.Id == id);
			Assert.Equal(10, Badge("dm_match_kills_20").Progress);
			Assert.True(Match("br-first", "br", false, 6, 750));
			Assert.True(Match("br-second", "br", true, 6, 750));
			Assert.Equal(0, Badge("dm_match_kills_10").Unlocked);
			Assert.Equal(0, Badge("br_match_kills_10").Unlocked);
			Assert.Equal(0, Badge("br_match_damage_1000").Unlocked);
			Assert.True(Match("dm-next", "dm", true, 0, 0));
			Assert.True(Badge("dm_match_kills_10").Unlocked > 0);
			Assert.True(Badge("dm_match_damage_1000").Unlocked > 0);
			Assert.True(Match("br-best", "br", true, 20, 5000));
			Assert.False(Match("br-best", "br", true, 20, 5000));
			var badges = store.BannerSettings(account).Badges.Where(b => b.Id.StartsWith("br_match_")).ToArray();
			Assert.Equal(5, badges.Length);
			Assert.All(badges, badge => Assert.EndsWith($"/badges/{badge.Id}.svg", badge.Icon));
			Assert.Equal(0, Badge("dm_match_damage_5000").Unlocked);
		}

		[Fact]
		public void The_Base_Configuration_Has_63_Valid_Achievements_And_A_Growing_Curve()
		{
			var cfg = ProgressionConfig.Default();
			Assert.Equal(63, cfg.Achievements.Count);
			Assert.Empty(cfg.Validate());
			Assert.Equal(14, ProgressionConfig.AllTracks().Count());
			Assert.Equal((1, 0L, 400L), cfg.Levels.Of(0));
			Assert.Equal((2, 0L, 761L), cfg.Levels.Of(400));
			Assert.Equal(cfg.Levels.Total(1500), cfg.Levels.Total(1499) + cfg.Levels.ToNext(1499));
			Assert.Equal((1500, 0L, cfg.Levels.ToNext(1500)), cfg.Levels.Of(cfg.Levels.Total(1500)));
			// 5 000 h en parties de 10 min, sans niveau maximum : joueur moyen ~1000, très bon joueur au moins ~5 fois plus
			const long matches = 5000 * 6;
			double average = cfg.MatchXp(false, 1, 600, 200) * 0.8 + cfg.MatchXp(true, 1, 600, 200) * 0.2;
			double strong = cfg.MatchXp(false, 7, 600, 1400) * 0.4 + cfg.MatchXp(true, 7, 600, 1400) * 0.6;
			int avgLevel = cfg.Levels.Of((long)(average * matches)).level, strongLevel = cfg.Levels.Of((long)(strong * matches)).level;
			Assert.InRange(avgLevel, 980, 1020);
			Assert.True(strongLevel >= 4.8 * avgLevel, $"moyen {avgLevel}, très bon {strongLevel}");
			cfg.Levels.Max = 100;
			Assert.Equal(100, cfg.Levels.Of(long.MaxValue / 4).level);
			var back = ProgressionConfig.Parse(cfg.ToJson());
			Assert.Equal(cfg.Achievements.Select(x => x.Id), back.Achievements.Select(x => x.Id));
			var configured = ProgressionConfig.Parse(File.ReadAllText(FindFile()));
			Assert.Empty(configured.Validate());
			Assert.Equal(cfg.Achievements.Select(x => x.Id), configured.Achievements.Select(x => x.Id));
		}

		private static string FindFile()
		{
			for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
			{
				string path = Path.Combine(dir.FullName, "netcode", "OpenEsport.Accounts", "progression.json");
				if (File.Exists(path)) return path;
			}
			throw new FileNotFoundException("progression.json");
		}
	}
}
