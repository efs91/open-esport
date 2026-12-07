using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenEsport.Core
{
	/// <summary>Une carte jouable : identifiant (nom du fichier .world sans extension), nom affiché, scène Godot et fichier exporté (assets/maps), mode de jeu.</summary>
	public sealed class MapInfo
	{
		public string Key, Label, Scene, File;
		public GameMode Mode;
	}

	/// <summary>
	/// Les cartes du jeu, par mode. Le battle royale en a plusieurs (Frontière V3 par défaut, Frontière V1 pour revenir en arrière) ;
	/// les autres modes ont chacun la leur (celle de <see cref="Modes"/>). Laquelle se joue : voir <see cref="MapRotation"/>.
	/// </summary>
	public static class Maps
	{
		public static readonly MapInfo[] All = Build();

		/// <summary>
		/// Le lobby d'attente du battle royale (copie de la carte du 1 VS 1) : on y attend le départ, armes au sol, on peut s'y battre.
		/// Ce n'est la carte d'aucun mode (absente des listes et des rotations).
		/// </summary>
		public static readonly MapInfo Lobby = new MapInfo { Key = "lobby", Label = "Lobby", Scene = "res://scenes/maps/Lobby.tscn", File = "lobby.world", Mode = GameMode.BattleRoyale };

		private static MapInfo[] Build()
		{
			var list = new List<MapInfo>
			{
				new MapInfo { Key = "frontierev3", Label = "Frontière V3", Scene = "res://scenes/maps/FrontiereV3.tscn", File = "frontierev3.world", Mode = GameMode.BattleRoyale },
				new MapInfo { Key = "frontiere01", Label = "Frontière V1", Scene = "res://scenes/maps/Frontiere01.tscn", File = "frontiere01.world", Mode = GameMode.BattleRoyale },
			};
			foreach (var m in Modes.All)
				if (!list.Any(x => x.Mode == m.Mode && x.File == m.MapFile))
					list.Add(new MapInfo { Key = KeyOfFile(m.MapFile), Label = LabelOf(KeyOfFile(m.MapFile)), Scene = m.MapScene, File = m.MapFile, Mode = m.Mode });
			return list.ToArray();
		}

		private static string LabelOf(string key) => key switch { "relais" => "Relais", "drapeau" => "Drapeau", "sabotage" => "Sabotage", "controle" => "Contrôle", "duel" => "Duel", _ => key };

		/// <summary>Identifiant d'une carte d'après son fichier (« frontierev3.world » ou un chemin -> « frontierev3 »).</summary>
		public static string KeyOfFile(string file) => string.IsNullOrEmpty(file) ? "" : Path.GetFileNameWithoutExtension(file.Replace('\\', '/')).ToLowerInvariant();

		/// <summary>La carte <paramref name="key"/> jouable dans le mode <paramref name="mode"/>, ou null.</summary>
		public static MapInfo Get(string key, GameMode mode) => All.FirstOrDefault(m => m.Mode == mode && m.Key == key);
		/// <summary>La carte <paramref name="key"/> (quel que soit le mode), ou null.</summary>
		public static MapInfo Get(string key) => key == Lobby.Key ? Lobby : All.FirstOrDefault(m => m.Key == key);

		public static IEnumerable<MapInfo> ForMode(GameMode mode) => All.Where(m => m.Mode == mode);

		/// <summary>Carte par défaut d'un mode (celle de <see cref="Modes"/>).</summary>
		public static MapInfo DefaultFor(GameMode mode) => Get(KeyOfFile(Modes.Get(mode).MapFile), mode) ?? ForMode(mode).First();

		/// <summary>La carte <paramref name="key"/> si elle se joue dans ce mode, sinon celle par défaut du mode.</summary>
		public static MapInfo Resolve(string key, GameMode mode) => key == Lobby.Key ? Lobby : (string.IsNullOrEmpty(key) ? null : Get(key, mode)) ?? DefaultFor(mode);
	}

	/// <summary>Rotation des cartes d'un mode : la liste jouée à tour de rôle, et la durée de chacune.</summary>
	public sealed class MapRotationEntry
	{
		/// <summary>Cartes dans l'ordre ; une seule = la carte en cours pour tout le monde, sans rotation.</summary>
		[JsonPropertyName("maps")] public List<string> Maps { get; set; } = new List<string>();
		/// <summary>Durée de chaque carte, en <see cref="Unit"/>.</summary>
		[JsonPropertyName("every")] public int Every { get; set; } = 60;
		/// <summary><c>minutes</c> ou <c>hours</c>.</summary>
		[JsonPropertyName("unit")] public string Unit { get; set; } = "minutes";
		/// <summary>Début de la rotation (UTC) : la première carte de la liste se joue à partir de cet instant.</summary>
		[JsonPropertyName("since")] public DateTime Since { get; set; } = DateTime.UnixEpoch;

		[JsonIgnore] public TimeSpan Period => Unit == "hours" ? TimeSpan.FromHours(Math.Max(1, Every)) : TimeSpan.FromMinutes(Math.Max(1, Every));

		/// <summary>Index de la carte jouée à l'instant <paramref name="utcNow"/>, et quand elle laisse la place à la suivante.</summary>
		public int IndexAt(DateTime utcNow, out DateTime until)
		{
			until = DateTime.MaxValue;
			if (Maps.Count <= 1) return 0;
			long period = Period.Ticks;
			long elapsed = Math.Max(0, (utcNow - Since.ToUniversalTime()).Ticks);
			long slot = elapsed / period;
			until = Since.ToUniversalTime().AddTicks((slot + 1) * period);
			return (int)(slot % Maps.Count);
		}
	}

	/// <summary>
	/// Carte en cours de chaque mode, pour tout le monde (fichier <c>maps.json</c>, réglé dans le panneau Open Esport de l'éditeur) :
	/// le matchmaking lance chaque nouveau serveur sur la carte du moment. Sans réglage pour un mode : sa carte par défaut (Frontière V3 en battle royale).
	/// <code>{ "modes": { "br": { "maps": ["frontierev3", "frontiere01"], "every": 2, "unit": "hours", "since": "2026-12-03T10:00:00Z" } } }</code>
	/// </summary>
	public sealed class MapRotation
	{
		[JsonPropertyName("modes")] public Dictionary<string, MapRotationEntry> Modes { get; set; } = new Dictionary<string, MapRotationEntry>();

		private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { WriteIndented = true, PropertyNameCaseInsensitive = true };

		public static MapRotation Parse(string json) => JsonSerializer.Deserialize<MapRotation>(json, Json) ?? new MapRotation();
		public string ToJson() => JsonSerializer.Serialize(this, Json);

		/// <summary>Lit le fichier ; absent ou illisible : aucune rotation (cartes par défaut).</summary>
		public static MapRotation Load(string path)
		{
			try { return File.Exists(path) ? Parse(File.ReadAllText(path)) : new MapRotation(); }
			catch (Exception) { return new MapRotation(); }
		}

		public MapRotationEntry For(GameMode mode) => Modes.TryGetValue(OpenEsport.Core.Modes.Get(mode).Key, out var e) ? e : null;

		/// <summary>La carte du mode à l'instant <paramref name="utcNow"/> : celle de la rotation (les identifiants inconnus sont ignorés), sinon celle par défaut.</summary>
		public MapInfo Current(GameMode mode, DateTime utcNow) => Current(mode, utcNow, out _);

		public MapInfo Current(GameMode mode, DateTime utcNow, out DateTime until)
		{
			until = DateTime.MaxValue;
			var e = For(mode);
			if (e == null) return Maps.DefaultFor(mode);
			var valid = new MapRotationEntry { Maps = e.Maps.Where(k => Maps.Get(k, mode) != null).ToList(), Every = e.Every, Unit = e.Unit, Since = e.Since };
			if (valid.Maps.Count == 0) return Maps.DefaultFor(mode);
			return Maps.Get(valid.Maps[valid.IndexAt(utcNow, out until)], mode);
		}
	}
}
