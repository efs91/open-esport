using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using OpenEsport.Core;

namespace OpenEsport.Accounts
{
	public sealed partial class AccountStore
	{
		private void CreateBannerTable(SqliteConnection c) => Exec(c, "CREATE TABLE IF NOT EXISTS banners ("
			+ "account_id INTEGER PRIMARY KEY, frame_id TEXT NOT NULL, theme_id TEXT NOT NULL, "
			+ "accent TEXT, legend TEXT, badge_one TEXT, badge_two TEXT, badge_three TEXT)");

		/// <summary>
		/// Carte d'un joueur pour un mode : celle de <paramref name="subject"/> (légende ou personnage, <see cref="CardSubject"/>) avec ses propres statistiques dans ce mode.
		/// Sans sujet : la légende de sa présentation (parties avec légendes), sinon son personnage choisi.
		/// </summary>
		public PlayerBanner Banner(long accountId, GameMode mode, bool? legends, string subject = null) => Run(c =>
		{
			string login = Query(c, "SELECT login FROM accounts WHERE id = @a", r => r.GetString(0), ("@a", accountId)).FirstOrDefault();
			if (login == null) return null;
			string key = Modes.Get(mode).Key;
			if (subject != null && !CardSubject.Valid(subject)) subject = null;

			var progress = ReadProgress(c, accountId);
			var options = ReadBannerOptions(c, accountId, progress, subject, key);
			var loadout = options.Loadout;
			if (subject == null)
				subject = legends != false && loadout.LegendKey != null ? "legend:" + loadout.LegendKey : CardSubject.OfCharacter(SelectedCharacter(c, accountId));
			var frame = options.Frames.First(f => f.Id == loadout.FrameId);
			var theme = options.Themes.First(t => t.Id == loadout.ThemeId);
			var badges = options.Badges.ToDictionary(b => b.Id);
			var assigned = loadout.BadgeIds.Select(id => id == null ? null : badges[id]).ToArray();
			// aucun badge choisi : le badge de niveau, puis les derniers débloqués (ceux du mode de la carte d'abord)
			if (loadout.AutoBadges && assigned.All(b => b == null))
				assigned = new[] { badges[BannerCatalog.LevelBadgeId] }
					.Concat(options.Badges.Where(b => b.Id != BannerCatalog.LevelBadgeId).OrderByDescending(b => b.Mode == key).ThenByDescending(b => b.UnlockedAt))
					.Concat(Enumerable.Repeat<BannerBadge>(null, BannerCatalog.BadgeSlots)).Take(BannerCatalog.BadgeSlots).ToArray();

			var legend = options.Legends.FirstOrDefault(l => l.Key == CardSubject.LegendKey(subject));
			var character = Query(c, "SELECT name, appearance FROM characters WHERE id = @i AND account_id = @a",
				r => (Name: r.GetString(0), Appearance: r.GetString(1)), ("@i", CardSubject.CharacterId(subject)), ("@a", accountId)).FirstOrDefault();
			var portrait = legend != null ? new BannerPortrait("legend", legend.Name, Image: legend.Portrait)
				: character.Name != null ? new BannerPortrait("character", character.Name, Appearance: character.Appearance)
				: new BannerPortrait("default", null, BannerCatalog.DefaultPortrait);
			if (legend == null && character.Name == null) subject = null;           // personnage supprimé, ou d'un autre compte
			var track = legends.HasValue ? progress.Tracks.First(t => t.Mode == key && t.Legends == legends.Value) : null;
			var stats = subject != null ? CardStats(c, accountId, subject, key) : new BannerStats(0, 0, 0);
			return new PlayerBanner(accountId, login, key, legends, progress.General.Level, track?.Level,
				portrait, frame, theme, loadout.AccentColor ?? theme.AccentColor, assigned, stats, subject);
		});

		/// <summary>Ce qu'on peut mettre sur une carte (badges débloqués, cadres, thèmes) et sa présentation actuelle (sans sujet : celle de base du compte).</summary>
		public BannerOptions BannerSettings(long accountId, string subject = null, string mode = null) => Run(c =>
		{
			if (subject != null && !CardSubject.Valid(subject)) subject = null;
			string key = mode != null && Modes.TryParse(mode, out var gm) ? Modes.Get(gm).Key : null;
			return ReadBannerOptions(c, accountId, ReadProgress(c, accountId), key == null ? null : subject, key);
		});

		/// <summary>Remplace les préférences en une seule écriture après validation par le serveur.</summary>
		public string SetBanner(long accountId, BannerLoadout loadout, string subject = null, string mode = null) => Run(c =>
		{
			if (loadout == null) return "Carte joueur manquante.";
			if ((subject == null) != (mode == null) || (subject != null && (!CardSubject.Valid(subject) || !Modes.TryParse(mode, out _)))) return "Carte inconnue.";
			if (!BannerCatalog.Frames.Any(f => f.Id == loadout.FrameId)) return "Cadre inconnu.";
			if (!BannerCatalog.Themes.Any(t => t.Id == loadout.ThemeId)) return "Thème inconnu.";
			if (!ValidAccent(loadout.AccentColor)) return "Couleur d’accent invalide. Utilise #RRGGBB.";
			if (loadout.LegendKey != null && !BannerCatalog.Legends.Any(l => l.Key == loadout.LegendKey))
				return "Légende inconnue.";
			if (loadout.BadgeIds == null || loadout.BadgeIds.Length != BannerCatalog.BadgeSlots)
				return "La carte doit contenir trois emplacements de badges.";

			// le badge de niveau et les badges débloqués ; le même badge peut occuper plusieurs emplacements
			var unlocked = UnlockedBadges(ReadProgress(c, accountId)).Select(b => b.Id).ToHashSet();
			unlocked.Add(BannerCatalog.LevelBadgeId);
			foreach (var badge in loadout.BadgeIds)
				if (badge != null && !unlocked.Contains(badge)) return "Badge inconnu ou non débloqué.";

			// une carte (légende ou personnage, dans un mode) ou la présentation de base du compte
			if (subject != null)
			{
				Exec(c, "INSERT INTO banner_cards(account_id, subject, mode, frame_id, theme_id, accent, legend, badge_one, badge_two, badge_three, auto_badges) "
					+ "VALUES(@a, @s, @m, @f, @t, @c, @l, @b1, @b2, @b3, @auto) ON CONFLICT(account_id, subject, mode) DO UPDATE SET "
					+ "frame_id = excluded.frame_id, theme_id = excluded.theme_id, accent = excluded.accent, legend = excluded.legend, "
					+ "badge_one = excluded.badge_one, badge_two = excluded.badge_two, badge_three = excluded.badge_three, auto_badges = excluded.auto_badges", ("@auto", loadout.AutoBadges ? 1 : 0),
					("@a", accountId), ("@s", subject), ("@m", Modes.Get(Modes.TryParse(mode, out var gm) ? gm : GameMode.BattleRoyale).Key), ("@f", loadout.FrameId), ("@t", loadout.ThemeId), ("@c", loadout.AccentColor?.ToUpperInvariant()),
					("@l", loadout.LegendKey), ("@b1", loadout.BadgeIds[0]), ("@b2", loadout.BadgeIds[1]), ("@b3", loadout.BadgeIds[2]));
				return null;
			}
			Exec(c, "INSERT INTO banners(account_id, frame_id, theme_id, accent, legend, badge_one, badge_two, badge_three, auto_badges) "
				+ "VALUES(@a, @f, @t, @c, @l, @b1, @b2, @b3, @auto) ON CONFLICT(account_id) DO UPDATE SET "
				+ "frame_id = excluded.frame_id, theme_id = excluded.theme_id, accent = excluded.accent, legend = excluded.legend, "
				+ "badge_one = excluded.badge_one, badge_two = excluded.badge_two, badge_three = excluded.badge_three, auto_badges = excluded.auto_badges", ("@auto", loadout.AutoBadges ? 1 : 0),
				("@a", accountId), ("@f", loadout.FrameId), ("@t", loadout.ThemeId), ("@c", loadout.AccentColor?.ToUpperInvariant()),
				("@l", loadout.LegendKey), ("@b1", loadout.BadgeIds[0]), ("@b2", loadout.BadgeIds[1]), ("@b3", loadout.BadgeIds[2]));
			return null;
		});

		private static bool ValidAccent(string accent) =>
			accent == null || (accent.Length == 7 && accent[0] == '#' && accent.Skip(1).All(Uri.IsHexDigit));

		private static BannerBadge[] UnlockedBadges(ProgressView progress) => progress.Achievements
			.Where(a => a.Unlocked > 0)
			.Select(a => new BannerBadge(a.Id, a.Name, a.Description, BannerCatalog.BadgeIcon(a.Goal, a.Mode, a.Style), a.Mode, a.Style, a.Unlocked))
			.OrderByDescending(b => b.UnlockedAt).ThenBy(b => b.Id, StringComparer.Ordinal).ToArray();

		private static BannerOptions ReadBannerOptions(SqliteConnection c, long accountId, ProgressView progress, string subject = null, string mode = null)
		{
			static BannerLoadout Read(SqliteDataReader r) => new BannerLoadout
			{
				FrameId = r.GetString(0), ThemeId = r.GetString(1),
				AccentColor = NullableText(r, 2), LegendKey = NullableText(r, 3),
				BadgeIds = new[] { NullableText(r, 4), NullableText(r, 5), NullableText(r, 6) },
				AutoBadges = r.GetInt32(7) != 0,
			};
			// la présentation propre à la carte, sinon celle du compte
			var loadout = (subject != null && mode != null
					? Query(c, "SELECT frame_id, theme_id, accent, legend, badge_one, badge_two, badge_three, auto_badges FROM banner_cards WHERE account_id = @a AND subject = @s AND mode = @m", Read, ("@a", accountId), ("@s", subject), ("@m", mode)).FirstOrDefault()
					: null)
				?? Query(c, "SELECT frame_id, theme_id, accent, legend, badge_one, badge_two, badge_three, auto_badges FROM banners WHERE account_id = @a", Read, ("@a", accountId)).FirstOrDefault()
				?? new BannerLoadout();

			// en tête de la liste : le badge de niveau (niveau général), toujours disponible
			var level = BannerCatalog.LevelBadge(progress.General.Level);
			var badges = new[] { new BannerBadge(BannerCatalog.LevelBadgeId, "Badge de niveau", null, level.Icon, null, null, 0) }.Concat(UnlockedBadges(progress)).ToArray();
			if (!BannerCatalog.Frames.Any(f => f.Id == loadout.FrameId)) loadout.FrameId = BannerCatalog.DefaultFrame;
			if (!BannerCatalog.Themes.Any(t => t.Id == loadout.ThemeId)) loadout.ThemeId = BannerCatalog.DefaultTheme;
			if (!ValidAccent(loadout.AccentColor)) loadout.AccentColor = null;
			if (!BannerCatalog.Legends.Any(l => l.Key == loadout.LegendKey)) loadout.LegendKey = null;
			for (int i = 0; i < loadout.BadgeIds.Length; i++)
				if (!badges.Any(b => b.Id == loadout.BadgeIds[i])) loadout.BadgeIds[i] = null;

			return new BannerOptions(loadout, BannerCatalog.Frames, BannerCatalog.Themes, BannerCatalog.Legends, badges, progress.General.Level);
		}

		private static string NullableText(SqliteDataReader row, int field) => row.IsDBNull(field) ? null : row.GetString(field);
	}
}
