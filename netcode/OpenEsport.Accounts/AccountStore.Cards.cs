using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using OpenEsport.Core;

namespace OpenEsport.Accounts
{
	/// <summary>Cartes joueur : une par légende ou personnage (<see cref="CardSubject"/>) et par mode, avec leurs statistiques et leur présentation.</summary>
	public sealed partial class AccountStore
	{
		private void CreateCardTables(SqliteConnection c)
		{
			// progression propre à chaque personnage ou légende, par piste (mode et façon de jouer) : ses badges en viennent
			bool fresh = !Query(c, "SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'subject_progress'", r => r.GetString(0)).Any();
			Exec(c, "CREATE TABLE IF NOT EXISTS subject_progress(account_id INTEGER NOT NULL, subject TEXT NOT NULL, track TEXT NOT NULL, matches INTEGER NOT NULL DEFAULT 0, "
				+ "wins INTEGER NOT NULL DEFAULT 0, kills INTEGER NOT NULL DEFAULT 0, damage INTEGER NOT NULL DEFAULT 0, best_kills INTEGER NOT NULL DEFAULT 0, best_damage INTEGER NOT NULL DEFAULT 0, "
				+ "PRIMARY KEY(account_id, subject, track))");
			// première fois : reprise des cartes déjà jouées (une légende = parties avec légendes ; un personnage = parties classiques)
			if (fresh && Query(c, "SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'card_stats'", r => r.GetString(0)).Any())
				Exec(c, "INSERT OR IGNORE INTO subject_progress(account_id, subject, track, matches, wins, kills, damage) "
					+ "SELECT account_id, subject, mode || ':' || CASE WHEN subject LIKE 'legend:%' THEN 'legends' ELSE 'classic' END, matches, wins, kills, damage FROM card_stats");
			Exec(c, "CREATE TABLE IF NOT EXISTS card_stats(account_id INTEGER NOT NULL, subject TEXT NOT NULL, mode TEXT NOT NULL, matches INTEGER NOT NULL DEFAULT 0, "
				+ "wins INTEGER NOT NULL DEFAULT 0, kills INTEGER NOT NULL DEFAULT 0, damage INTEGER NOT NULL DEFAULT 0, PRIMARY KEY(account_id, subject, mode))");
			// présentation propre à une carte (sinon celle du compte, table banners)
			Exec(c, "CREATE TABLE IF NOT EXISTS banner_cards(account_id INTEGER NOT NULL, subject TEXT NOT NULL, mode TEXT NOT NULL, frame_id TEXT NOT NULL, theme_id TEXT NOT NULL, "
				+ "accent TEXT, legend TEXT, badge_one TEXT, badge_two TEXT, badge_three TEXT, PRIMARY KEY(account_id, subject, mode))");
			// badges automatiques ou choisis (bases d'avant : automatiques, ce qui ne change rien aux cartes déjà réglées)
			foreach (var table in new[] { "banners", "banner_cards" })
				if (!Query(c, $"PRAGMA table_info({table})", r => r.GetString(1)).Contains("auto_badges"))
					Exec(c, $"ALTER TABLE {table} ADD COLUMN auto_badges INTEGER NOT NULL DEFAULT 1");
		}

		private static long SelectedCharacter(SqliteConnection c, long account) =>
			Query(c, "SELECT p.id FROM accounts a JOIN characters p ON p.id = a.selected_character AND p.account_id = a.id WHERE a.id = @a", r => r.GetInt64(0), ("@a", account)).FirstOrDefault();

		/// <summary>La carte d'une partie : la légende jouée (partie avec légendes), sinon le personnage joué (à défaut, celui que le compte a choisi).</summary>
		private static string CardOf(SqliteConnection c, PlayerResult p, bool legends)
		{
			if (legends && p.Legend > 0 && Core.CardSubject.OfLegend((byte)p.Legend) is { } legend) return legend;
			long id = p.Character > 0 && Count(c, "SELECT COUNT(*) FROM characters WHERE id = @i AND account_id = @a", ("@i", p.Character), ("@a", p.AccountId)) > 0
				? p.Character : SelectedCharacter(c, p.AccountId);
			return Core.CardSubject.OfCharacter(id);
		}

		private void AddCardStats(SqliteConnection c, long account, string subject, string mode, int matches, int wins, int kills, long damage)
		{
			if (subject == null || matches <= 0) return;
			Exec(c, "INSERT INTO card_stats(account_id, subject, mode, matches, wins, kills, damage) VALUES(@a, @s, @m, @n, @w, @k, @d) "
				+ "ON CONFLICT(account_id, subject, mode) DO UPDATE SET matches = matches + @n, wins = wins + @w, kills = kills + @k, damage = damage + @d",
				("@a", account), ("@s", subject), ("@m", mode), ("@n", matches), ("@w", wins), ("@k", kills), ("@d", damage));
		}

		/// <summary>Partie d'un personnage ou d'une légende : sa progression sur la piste de la partie (meilleure partie comprise).</summary>
		private void AddSubjectProgress(SqliteConnection c, long account, string subject, string track, bool won, int kills, long damage)
		{
			if (subject == null) return;
			Exec(c, "INSERT INTO subject_progress(account_id, subject, track, matches, wins, kills, damage, best_kills, best_damage) VALUES(@a, @s, @t, 1, @w, @k, @d, @k, @d) "
				+ "ON CONFLICT(account_id, subject, track) DO UPDATE SET matches = matches + 1, wins = wins + @w, kills = kills + @k, damage = damage + @d, "
				+ "best_kills = MAX(best_kills, @k), best_damage = MAX(best_damage, @d)",
				("@a", account), ("@s", subject), ("@t", track), ("@w", won ? 1 : 0), ("@k", kills), ("@d", damage));
		}

		/// <summary>
		/// Badges d'un personnage ou d'une légende : les succès qu'il remplit lui-même (première partie, victoire, éliminations ou dégâts en une partie…).
		/// Le badge de niveau, lui, est celui du compte.
		/// </summary>
		private BannerBadge[] SubjectBadges(SqliteConnection c, long account, string subject)
		{
			if (subject == null) return Array.Empty<BannerBadge>();
			var rows = Query(c, "SELECT track, matches, wins, kills, best_kills, best_damage FROM subject_progress WHERE account_id = @a AND subject = @s",
				r => (Track: r.GetString(0), Matches: r.GetInt64(1), Wins: r.GetInt64(2), Kills: r.GetInt64(3), BestKills: r.GetInt64(4), BestDamage: r.GetInt64(5)),
				("@a", account), ("@s", subject)).ToList();
			var list = new List<BannerBadge>();
			foreach (var a in Progression().Achievements)
			{
				if (!a.Enabled) continue;
				var mine = rows.Where(r => a.Covers(r.Track)).ToList();
				if (mine.Count == 0) continue;
				long value = a.Goal switch
				{
					ProgressionConfig.GoalWon => mine.Sum(r => r.Wins),
					ProgressionConfig.GoalKills => mine.Sum(r => r.Kills),
					ProgressionConfig.GoalMatchKills => mine.Max(r => r.BestKills),
					ProgressionConfig.GoalMatchDamage => mine.Max(r => r.BestDamage),
					_ => mine.Sum(r => r.Matches),
				};
				if (value < Math.Max(1, a.Count)) continue;
				list.Add(new BannerBadge(a.Id, a.Name, a.Description, BannerCatalog.BadgeIcon(a.Goal, a.Mode, a.Style, a.Count), a.Mode, a.Style, 0));
			}
			return list.ToArray();
		}

		private static BannerStats CardStats(SqliteConnection c, long account, string subject, string mode) =>
			Query(c, "SELECT wins, kills, damage FROM card_stats WHERE account_id = @a AND subject = @s AND mode = @m",
				r => new BannerStats(r.GetInt32(0), r.GetInt32(1), r.GetInt64(2)), ("@a", account), ("@s", subject), ("@m", mode)).FirstOrDefault() ?? new BannerStats(0, 0, 0);
	}
}
