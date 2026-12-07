using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenEsport.Core
{
	public sealed record BannerFrame(string Id, string Name, string Image);
	public sealed record BannerTheme(string Id, string Name, string Background, string TextColor, string AccentColor);
	public sealed record BannerLegend(string Key, string Name, string Portrait);
	public sealed record BannerBadge(string Id, string Name, string Description, string Icon, string Mode,
		string Style, long UnlockedAt);
	public sealed record BannerLevelBadge(int DisplayLevel, int Stars, string Icon);
	public sealed record BannerStats(int Wins, int Kills, long Damage);
	public sealed record BannerPortrait(string Kind, string Name, string Image = null, string Appearance = null);

	/// <summary>Préférences du compte. Les cases nulles conservent leur emplacement.</summary>
	public sealed class BannerLoadout
	{
		public string FrameId { get; set; } = BannerCatalog.DefaultFrame;
		public string ThemeId { get; set; } = BannerCatalog.DefaultTheme;
		public string AccentColor { get; set; }
		public string LegendKey { get; set; }
		public string[] BadgeIds { get; set; } = new string[BannerCatalog.BadgeSlots];
		/// <summary>Badges automatiques (badge de niveau puis derniers débloqués) tant qu'aucun n'est posé ; faux : la carte montre exactement les badges posés, aucun si tous sont vides.</summary>
		public bool AutoBadges { get; set; } = true;
	}

	/// <summary>Données de la carte, indépendantes du rendu et choisies pour le mode demandé.</summary>
	public sealed record PlayerBanner(long AccountId, string PlayerName, string Mode, bool? Legends,
		int GeneralLevel, int? ModeLevel, BannerPortrait Portrait, BannerFrame Frame, BannerTheme Theme,
		string AccentColor, BannerBadge[] Badges, BannerStats Stats, string Subject = null)
	{
		public BannerLevelBadge GeneralLevelBadge => BannerCatalog.LevelBadge(GeneralLevel);
		public BannerLevelBadge ModeLevelBadge => ModeLevel is int level ? BannerCatalog.LevelBadge(level) : null;
	}

	public sealed record BannerOptions(BannerLoadout Loadout, IReadOnlyList<BannerFrame> Frames,
		IReadOnlyList<BannerTheme> Themes, IReadOnlyList<BannerLegend> Legends, IReadOnlyList<BannerBadge> Badges, int GeneralLevel = 1);

	/// <summary>
	/// Ce que montre une carte : une légende (« legend:vesper ») ou un personnage créé par le joueur (« char:12 », identifiant du compte).
	/// Chaque joueur a une carte par légende ou personnage et par mode, avec ses propres victoires, éliminations et dégâts.
	/// </summary>
	public static class CardSubject
	{
		public static string OfLegend(byte legend) => Legends.Get((LegendId)legend) is { } d ? "legend:" + d.Key : null;
		public static string OfCharacter(long id) => id > 0 ? "char:" + id : null;

		/// <summary>La légende d'une carte (sa clé), ou null.</summary>
		public static string LegendKey(string subject) => subject != null && subject.StartsWith("legend:", StringComparison.Ordinal) ? subject.Substring(7) : null;

		/// <summary>Le personnage d'une carte (identifiant), ou 0.</summary>
		public static long CharacterId(string subject) => subject != null && subject.StartsWith("char:", StringComparison.Ordinal) && long.TryParse(subject.Substring(5), out long id) ? id : 0;

		public static bool Valid(string subject) => CharacterId(subject) > 0 || BannerCatalog.Legends.Any(l => l.Key == LegendKey(subject));
	}

	public static class BannerCatalog
	{
		public const int BadgeSlots = 3;
		/// <summary>Le badge de niveau (niveau général) : un badge comme les autres, qu'on pose où l'on veut sur sa carte.</summary>
		public const string LevelBadgeId = "level";
		public const string DefaultFrame = "orbite";
		public const string DefaultTheme = "orbite";
		private const string Assets = "res://assets/ui/player_banners/";
		public const string DefaultPortrait = Assets + "portrait-neutre.svg";
		public static IReadOnlyList<BannerFrame> Frames { get; } = Array.AsReadOnly(new[]
		{
			new BannerFrame("orbite", "Orbite", Assets + "cadre-orbite.png"),
			new BannerFrame("crete", "Crête", Assets + "cadre-crete.png"),
		});
		public static IReadOnlyList<BannerTheme> Themes { get; } = Array.AsReadOnly(new[]
		{
			new BannerTheme("orbite", "Orbite", Assets + "fond-orbite.png", "#F0FAFF", "#6CD6DE"),
			new BannerTheme("crete", "Crête", Assets + "fond-crete.png", "#FFF4E4", "#E0AA67"),
		});
		public static IReadOnlyList<BannerLegend> Legends { get; } = Array.AsReadOnly(
			Enumerable.Range(1, global::OpenEsport.Core.Legends.Count).Select(i =>
			{
				var legend = global::OpenEsport.Core.Legends.Get((LegendId)i);
				return new BannerLegend(legend.Key, legend.Name,
					$"res://assets/legends/{legend.Key}/{legend.Key}_portrait.png");
			}).ToArray());

		public static BannerLevelBadge LevelBadge(int level)
		{
			const int cycle = 500;
			const int maxStars = 5;
			int badgeLevel = Math.Clamp(level, 0, cycle * maxStars);
			int stars = badgeLevel / cycle;
			int remainder = badgeLevel % cycle;
			int displayLevel = stars > 0 && remainder == 0 ? cycle : remainder;
			int color = stars == 0 ? displayLevel switch
			{
				< 10 => 1,
				< 50 => 2,
				< 100 => 3,
				< 200 => 4,
				< 300 => 5,
				< 400 => 6,
				_ => 7,
			} : Math.Min(displayLevel / 100, 4) + 3;
			return new BannerLevelBadge(displayLevel, stars, $"{Assets}levels/stars-{stars}-color-{color}.svg");
		}

		public static string BadgeIcon(string goal, string mode = null, string style = null, int count = 0)
		{
			if (mode is "br" or "dm" or "tdm" or "ctf" or "sab" or "ctl" or "1v1")
			{
				if (style is ProgressionConfig.Classic or ProgressionConfig.Legends &&
					goal is ProgressionConfig.GoalPlayed or ProgressionConfig.GoalWon)
					return $"{Assets}badges/{mode}_{style}_{goal}.svg";
				if ((goal == ProgressionConfig.GoalMatchKills && count is 10 or 20) ||
					(goal == ProgressionConfig.GoalMatchDamage && count is 1000 or 2000 or 5000))
					return $"{Assets}badges/{mode}_{goal}_{count}.svg";
			}

			return Assets + (goal switch
			{
				ProgressionConfig.GoalWon => "badge-victoire.svg",
				ProgressionConfig.GoalKills or ProgressionConfig.GoalMatchKills => "badge-eliminations.svg",
				ProgressionConfig.GoalMatchDamage => "badge-degats.svg",
				_ => "badge-participation.svg",
			});
		}
	}
}
