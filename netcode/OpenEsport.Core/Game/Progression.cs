using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenEsport.Core
{
	/// <summary>
	/// Progression des joueurs : niveaux et succès. Un niveau par piste (chaque mode × classique / légendes, soit 14) et un niveau général.
	/// Chaque partie rapporte de l'expérience (XP) à sa piste et au niveau général ; un succès débloqué ajoute aussi son XP aux deux.
	/// Les règles, la courbe des niveaux et les succès sont dans netcode/OpenEsport.Accounts/progression.json, édité dans le panneau Open Esport (onglet « Progression »).
	/// </summary>
	public sealed class ProgressionConfig
	{
		public int Version { get; set; } = 1;
		public XpRules Xp { get; set; } = new XpRules();
		public LevelCurve Levels { get; set; } = new LevelCurve();
		public List<AchievementDef> Achievements { get; set; } = new List<AchievementDef>();

		/// <summary>Piste du niveau général (toutes les parties).</summary>
		public const string GeneralTrack = "all";
		/// <summary>Façons de jouer : « classic » (son personnage) et « legends » (avec légendes) ; « any » dans un succès = l'une ou l'autre.</summary>
		public const string Classic = "classic", Legends = "legends", AnyStyle = "any";
		/// <summary>Mode d'un succès valable dans tous les modes.</summary>
		public const string AnyMode = "*";
		/// <summary>Ce qu'un succès compte : parties jouées, gagnées, éliminations (cumulées sur les parties de sa piste).</summary>
		public const string GoalPlayed = "played", GoalWon = "won", GoalKills = "kills";
		public const string GoalMatchKills = "match_kills", GoalMatchDamage = "match_damage";
		public static readonly string[] Goals = { GoalPlayed, GoalWon, GoalKills, GoalMatchKills, GoalMatchDamage };
		public static readonly string[] Styles = { AnyStyle, Classic, Legends };
		public static bool IsMatchGoal(string goal) => goal is GoalMatchKills or GoalMatchDamage;

		/// <summary>Piste d'un mode et d'une façon de jouer : « br:legends », « tdm:classic »…</summary>
		public static string Track(string modeKey, bool legends) => modeKey + ":" + (legends ? Legends : Classic);

		/// <summary>Les 14 pistes (mode × façon de jouer), dans l'ordre des modes.</summary>
		public static IEnumerable<string> AllTracks()
		{
			foreach (var m in Modes.All) { yield return Track(m.Key, false); yield return Track(m.Key, true); }
		}

		private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
		{
			WriteIndented = true, PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		};

		public static ProgressionConfig Parse(string json) => JsonSerializer.Deserialize<ProgressionConfig>(json, Json) ?? Default();
		public string ToJson() => JsonSerializer.Serialize(this, Json);

		/// <summary>Le fichier, ou la configuration de base s'il manque ou est illisible.</summary>
		public static ProgressionConfig Load(string path)
		{
			try { if (File.Exists(path)) return Parse(File.ReadAllText(path)); }
			catch (Exception) { }
			return Default();
		}

		public void Save(string path) => File.WriteAllText(path, ToJson() + "\n");

		/// <summary>Configuration de base : règles d'XP, courbe et catalogue de succès.</summary>
		public static ProgressionConfig Default()
		{
			var c = new ProgressionConfig();
			c.Achievements.AddRange(BaseAchievements());
			return c;
		}

		/// <summary>Premières parties et victoires par piste, défis sur une partie par mode.</summary>
		public static IEnumerable<AchievementDef> BaseAchievements()
		{
			foreach (var m in Modes.All)
				foreach (bool legends in new[] { false, true })
				{
					string style = legends ? Legends : Classic, label = m.Label + (legends ? " (légendes)" : " (classique)");
					yield return new AchievementDef { Id = $"{m.Key}_{style}_played", Name = $"Première partie : {label}", Description = $"Jouer une partie de {label}.", Mode = m.Key, Style = style, Goal = GoalPlayed, Count = 1, Xp = 100 };
					yield return new AchievementDef { Id = $"{m.Key}_{style}_won", Name = $"Première victoire : {label}", Description = $"Gagner une partie de {label}.", Mode = m.Key, Style = style, Goal = GoalWon, Count = 1, Xp = 300 };
				}

			foreach (var m in Modes.All)
				foreach (var (goal, count) in new[] { (GoalMatchKills, 10), (GoalMatchKills, 20),
					(GoalMatchDamage, 1000), (GoalMatchDamage, 2000), (GoalMatchDamage, 5000) })
				{
					string amount = count >= 1000 ? $"{count / 1000} {count % 1000:D3}" : count.ToString();
					string metric = goal == GoalMatchKills ? "éliminations" : "dégâts";
					yield return new AchievementDef
					{
						Id = $"{m.Key}_{goal}_{count}", Name = $"{amount} {metric} : {m.Label}",
						Description = $"Atteindre {amount} {metric} en une seule partie de {m.Label}.",
						Mode = m.Key, Goal = goal, Count = count,
					};
				}
		}

		/// <summary>Problèmes qui empêchent d'enregistrer : identifiants vides, en double ou mal formés, mode, façon de jouer ou objectif inconnus.</summary>
		public List<string> Validate()
		{
			var errors = new List<string>();
			var seen = new HashSet<string>();
			foreach (var a in Achievements)
			{
				string who = string.IsNullOrWhiteSpace(a.Name) ? a.Id : a.Name;
				if (string.IsNullOrWhiteSpace(a.Id)) { errors.Add($"« {who} » : identifiant vide"); continue; }
				if (a.Id.Length > 64 || a.Id.Any(ch => !(char.IsLetterOrDigit(ch) && ch < 128 || ch == '_' || ch == '-'))) errors.Add($"« {a.Id} » : identifiant invalide (lettres sans accent, chiffres, _ et -, 64 au plus)");
				if (!seen.Add(a.Id)) errors.Add($"« {a.Id} » : identifiant en double");
				if (string.IsNullOrWhiteSpace(a.Name)) errors.Add($"« {a.Id} » : nom vide");
				if (a.Mode != AnyMode && Modes.All.All(m => m.Key != a.Mode)) errors.Add($"« {a.Id} » : mode inconnu ({a.Mode})");
				if (!Styles.Contains(a.Style)) errors.Add($"« {a.Id} » : façon de jouer inconnue ({a.Style})");
				if (!Goals.Contains(a.Goal)) errors.Add($"« {a.Id} » : objectif inconnu ({a.Goal})");
				if (IsMatchGoal(a.Goal) && a.Style != AnyStyle)
					errors.Add($"« {a.Id} » : un défi sur une partie accepte les styles classique et légendes.");
				if (a.Count < 1) errors.Add($"« {a.Id} » : il faut un nombre d'au moins 1");
				if (a.Xp < 0) errors.Add($"« {a.Id} » : XP négative");
			}
			if (Levels.First < 1 || Levels.Step < 0 || Levels.Max < 0 || Levels.Plateau < 0) errors.Add("Courbe des niveaux : premier palier ≥ 1, progression ≥ 0, palier et niveau maximum ≥ 0 (0 = aucun)");
			return errors;
		}

		/// <summary>XP gagnée en une partie, avant les succès. <paramref name="placement"/> : place de l'équipe en battle royale (bonus du top 5), 0 ailleurs.</summary>
		public long MatchXp(bool won, int kills, int seconds, long damage = 0, int placement = 0) =>
			Math.Max(0, Xp.Match + (won ? Xp.Win : placement >= 2 && placement <= 5 ? Xp.Top5 : 0) + (long)Xp.Kill * Math.Max(0, kills)
				+ (long)Xp.Damage * Math.Max(0, damage) / 100 + (long)Xp.PerMinute * Math.Max(0, seconds) / 60);
	}

	/// <summary>
	/// Expérience rapportée par une partie (s'ajoute à la piste de la partie et au niveau général). Comme sur Apex, elle vient surtout des performances
	/// (éliminations, dégâts, victoire, classement) : un très bon joueur gagne environ 5 fois plus d'XP qu'un joueur moyen dans le même temps.
	/// </summary>
	public sealed class XpRules
	{
		/// <summary>Partie terminée (quelle que soit l'issue).</summary>
		public int Match { get; set; }
		/// <summary>Victoire (battle royale : 1ʳᵉ place ; match à mort : 1ᵉʳ ; modes à équipes : équipe gagnante).</summary>
		public int Win { get; set; } = 300;
		/// <summary>Battle royale : équipe classée de la 2ᵉ à la 5ᵉ place.</summary>
		public int Top5 { get; set; } = 100;
		public int Kill { get; set; } = 60;
		/// <summary>XP pour 100 points de dégâts infligés.</summary>
		public int Damage { get; set; } = 10;
		/// <summary>Par minute passée dans la partie.</summary>
		public int PerMinute { get; set; } = 30;
	}

	/// <summary>
	/// Courbe des niveaux, comme sur Apex : il faut <see cref="First"/> XP pour passer du niveau 1 au 2, puis <see cref="Step"/> de plus à chaque niveau
	/// jusqu'au niveau <see cref="Plateau"/> ; ensuite chaque niveau coûte la même XP (le niveau suit donc l'XP : 5 fois plus d'XP, environ 5 fois plus de niveaux).
	/// Sans limite si <see cref="Max"/> vaut 0. Réglée pour qu'un joueur moyen (≈ 68 XP par minute) atteigne le niveau 1000 en 5 000 h, avec des premiers niveaux lents (niveau 2 en ≈ 1 h de jeu).
	/// </summary>
	public sealed class LevelCurve
	{
		public int First { get; set; } = 4000;
		public int Step { get; set; } = 298;
		/// <summary>Niveau à partir duquel le coût d'un niveau ne monte plus (0 = il monte toujours).</summary>
		public int Plateau { get; set; } = 58;
		/// <summary>Niveau maximum ; 0 = pas de limite.</summary>
		public int Max { get; set; }

		private const int Unlimited = 100_000_000;
		private int Cap => Max > 0 ? Max : Unlimited;

		/// <summary>XP pour passer du niveau <paramref name="level"/> au suivant.</summary>
		public long ToNext(int level)
		{
			int l = Plateau > 0 ? Math.Min(level, Plateau) : level;
			return Math.Max(1, First + (long)Step * Math.Max(0, l - 1));
		}

		/// <summary>Niveau atteint avec cette XP totale, XP déjà faite dans ce niveau, et XP qu'il faut pour le suivant (0 au niveau maximum).</summary>
		public (int level, long into, long next) Of(long xp)
		{
			int level = 1, cap = Cap;
			long left = Math.Max(0, xp);
			while (level < cap && left >= ToNext(level))
			{
				if (Plateau > 0 && level >= Plateau)
				{
					// palier : chaque niveau coûte pareil, on les compte d'un coup
					long cost = ToNext(level), n = Math.Min(left / cost, (long)cap - level);
					level += (int)n; left -= n * cost;
					break;
				}
				left -= ToNext(level); level++;
			}
			return level >= cap ? (cap, left, 0) : (level, left, ToNext(level));
		}

		/// <summary>XP totale pour atteindre ce niveau (aperçus).</summary>
		public long Total(int level)
		{
			long t = 0;
			int grow = Plateau > 0 ? Math.Min(level, Plateau) : level;
			for (int l = 1; l < grow; l++) t += ToNext(l);
			if (Plateau > 0 && level > Plateau) t += (long)(level - Plateau) * ToNext(Plateau);
			return t;
		}
	}

	/// <summary>
	/// Un succès se débloque quand le compteur cumulé ou le meilleur résultat en une partie atteint <see cref="Count"/>.
	/// Ses parties : celles de son mode (« * » = tous) et de sa façon de jouer (« any » = classique et légendes).
	/// Un succès créé plus tard se débloque à la partie suivante si le joueur remplit déjà la condition (les compteurs sont gardés).
	/// </summary>
	public sealed class AchievementDef
	{
		public string Id { get; set; } = "";
		public string Name { get; set; } = "";
		public string Description { get; set; } = "";
		public string Mode { get; set; } = ProgressionConfig.AnyMode;
		public string Style { get; set; } = ProgressionConfig.AnyStyle;
		public string Goal { get; set; } = ProgressionConfig.GoalPlayed;
		public int Count { get; set; } = 1;
		/// <summary>XP donnée au déblocage (à la piste de la partie qui le débloque et au niveau général).</summary>
		public int Xp { get; set; }
		/// <summary>Désactivé : ne se débloque plus (ceux déjà débloqués restent).</summary>
		public bool Enabled { get; set; } = true;
		/// <summary>Caché : on ne le montre pas aux joueurs avant qu'ils le débloquent.</summary>
		public bool Hidden { get; set; }

		/// <summary>Vrai si une piste (« br:legends »…) compte pour ce succès.</summary>
		public bool Covers(string track)
		{
			int sep = track.IndexOf(':');
			if (sep < 0) return false;
			string mode = track.Substring(0, sep), style = track.Substring(sep + 1);
			return (Mode == ProgressionConfig.AnyMode || Mode == mode) && (Style == ProgressionConfig.AnyStyle || Style == style);
		}
	}
}
