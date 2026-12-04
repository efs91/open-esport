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

		private static BannerStats CardStats(SqliteConnection c, long account, string subject, string mode) =>
			Query(c, "SELECT wins, kills, damage FROM card_stats WHERE account_id = @a AND subject = @s AND mode = @m",
				r => new BannerStats(r.GetInt32(0), r.GetInt32(1), r.GetInt64(2)), ("@a", account), ("@s", subject), ("@m", mode)).FirstOrDefault() ?? new BannerStats(0, 0, 0);
	}
}
