using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using OpenEsport.Core;

namespace OpenEsport.Accounts
{
	/// <summary>Niveau d'une piste (ou le niveau général) tel que le voit le joueur.</summary>
	public sealed class LevelView
	{
		public string Track { get; set; }
		public string Mode { get; set; }
		public bool Legends { get; set; }
		public int Level { get; set; }
		public long Xp { get; set; }
		/// <summary>XP faite dans le niveau en cours, et XP qu'il faut pour le suivant (0 = niveau maximum).</summary>
		public long Into { get; set; }
		public long Next { get; set; }
		public int Matches { get; set; }
		public int Wins { get; set; }
		public int Kills { get; set; }
		public long Damage { get; set; }
	}

	/// <summary>Un succès vu par un joueur : sa progression, débloqué ou non (un succès caché et pas encore débloqué n'a ni nom ni description).</summary>
	public sealed class AchievementView
	{
		public string Id { get; set; }
		public string Name { get; set; }
		public string Description { get; set; }
		public string Mode { get; set; }
		public string Style { get; set; }
		public string Goal { get; set; }
		public int Count { get; set; }
		public long Progress { get; set; }
		public int Xp { get; set; }
		public bool Hidden { get; set; }
		/// <summary>Date du déblocage (secondes Unix), 0 = pas encore.</summary>
		public long Unlocked { get; set; }
	}

	public sealed class ProgressView
	{
		public LevelView General { get; set; }
		public List<LevelView> Tracks { get; set; } = new List<LevelView>();
		public List<AchievementView> Achievements { get; set; } = new List<AchievementView>();
	}

	/// <summary>
	/// Fichier de progression (règles d'XP, courbe des niveaux, succès), relu dès qu'il change : l'onglet « Progression » du panneau Open Esport l'écrit,
	/// le déploiement l'apporte (git pull puis docker compose build). Sans fichier : la configuration de base.
	/// </summary>
	public sealed class ProgressionSource
	{
		private readonly string _path;
		private DateTime _stamp;
		private ProgressionConfig _config;
		private readonly object _gate = new object();

		public ProgressionSource(string path) { _path = path; }

		public ProgressionConfig Current
		{
			get
			{
				lock (_gate)
				{
					var stamp = _path != null && File.Exists(_path) ? File.GetLastWriteTimeUtc(_path) : DateTime.MinValue;
					if (_config == null || stamp != _stamp)
					{
						_stamp = stamp;
						_config = _path != null ? ProgressionConfig.Load(_path) : ProgressionConfig.Default();
					}
					return _config;
				}
			}
		}
	}

	public sealed partial class AccountStore
	{
		/// <summary>Règles de progression en vigueur (remplacée par le service selon son fichier ; configuration de base sinon).</summary>
		public Func<ProgressionConfig> Progression = ProgressionConfig.Default;

		private sealed class TrackRow { public string Track; public int Matches, Wins, Kills; public long Xp, Damage; }

		private void CreateProgressTables(SqliteConnection c)
		{
			// une ligne par compte et par piste (« br:legends »…) plus la piste générale « all » : compteurs et XP
			Exec(c, "CREATE TABLE IF NOT EXISTS progress(account_id INTEGER NOT NULL, track TEXT NOT NULL, matches INTEGER NOT NULL DEFAULT 0, wins INTEGER NOT NULL DEFAULT 0, kills INTEGER NOT NULL DEFAULT 0, damage INTEGER NOT NULL DEFAULT 0, seconds INTEGER NOT NULL DEFAULT 0, xp INTEGER NOT NULL DEFAULT 0, PRIMARY KEY(account_id, track))");
			Exec(c, "CREATE TABLE IF NOT EXISTS achievements(account_id INTEGER NOT NULL, id TEXT NOT NULL, unlocked INTEGER NOT NULL, PRIMARY KEY(account_id, id))");
		}

		private void AddProgress(SqliteConnection c, long account, string track, int matches, int wins, int kills, long damage, int seconds, long xp) =>
			Exec(c, "INSERT INTO progress(account_id, track, matches, wins, kills, damage, seconds, xp) VALUES(@a, @t, @m, @w, @k, @d, @s, @x) "
				+ "ON CONFLICT(account_id, track) DO UPDATE SET matches = matches + @m, wins = wins + @w, kills = kills + @k, damage = damage + @d, seconds = seconds + @s, xp = xp + @x",
				("@a", account), ("@t", track), ("@m", matches), ("@w", wins), ("@k", kills), ("@d", damage), ("@s", seconds), ("@x", xp));

		private static List<TrackRow> TrackRows(SqliteConnection c, long account) =>
			Query(c, "SELECT track, matches, wins, kills, xp, damage FROM progress WHERE account_id = @a", r => new TrackRow { Track = r.GetString(0), Matches = r.GetInt32(1), Wins = r.GetInt32(2), Kills = r.GetInt32(3), Xp = r.GetInt64(4), Damage = r.GetInt64(5) }, ("@a", account));

		private static List<(string Mode, long Kills, long Damage)> BestMatches(SqliteConnection c, long account) =>
			Query(c, "SELECT mode, MAX(kills), MAX(damage) FROM match_history WHERE account_id = @a GROUP BY mode",
				r => (r.GetString(0), r.GetInt64(1), r.GetInt64(2)), ("@a", account));

		private static long GoalValue(AchievementDef a, IEnumerable<TrackRow> rows,
			IEnumerable<(string Mode, long Kills, long Damage)> bestMatches)
		{
			if (ProgressionConfig.IsMatchGoal(a.Goal))
				return bestMatches.Where(r => a.Mode == ProgressionConfig.AnyMode || r.Mode == a.Mode)
					.Select(r => a.Goal == ProgressionConfig.GoalMatchKills ? r.Kills : r.Damage)
					.DefaultIfEmpty().Max();

			return rows.Where(r => a.Covers(r.Track)).Sum(r => a.Goal switch
			{
				ProgressionConfig.GoalWon => (long)r.Wins,
				ProgressionConfig.GoalKills => r.Kills,
				_ => r.Matches,
			});
		}

		/// <summary>
		/// Fin de partie d'un joueur (dans la transaction du rapport) : XP de la partie sur sa piste et au niveau général, puis les succès qu'il remplit désormais,
		/// dont l'XP s'ajoute aussi. Retourne toute l'XP gagnée (partie et succès).
		/// </summary>
		private long ApplyProgress(SqliteConnection c, PlayerResult p, string modeKey, bool legends, bool won)
		{
			var cfg = Progression();
			string track = ProgressionConfig.Track(modeKey, legends);
			int kills = Math.Max(0, p.Kills), seconds = Math.Max(0, p.Seconds);
			long damage = Math.Max(0, p.Damage), xp = cfg.MatchXp(won, kills, seconds, damage, modeKey == "br" ? p.Placement : 0);
			AddProgress(c, p.AccountId, track, 1, won ? 1 : 0, kills, damage, seconds, xp);
			AddProgress(c, p.AccountId, ProgressionConfig.GeneralTrack, 1, won ? 1 : 0, kills, damage, seconds, xp);
			UnlockAchievements(c, cfg, p.AccountId, track, out long bonus);
			return xp + bonus;
		}

		/// <summary>Débloque les succès que le compte remplit désormais ; leur XP va à <paramref name="track"/> et au niveau général.</summary>
		private List<string> UnlockAchievements(SqliteConnection c, ProgressionConfig cfg, long account, string track, out long bonus)
		{
			var done = new HashSet<string>(Query(c, "SELECT id FROM achievements WHERE account_id = @a", r => r.GetString(0), ("@a", account)));
			var rows = TrackRows(c, account).Where(r => r.Track != ProgressionConfig.GeneralTrack).ToList();
			List<(string Mode, long Kills, long Damage)> bestMatches = null;
			var unlocked = new List<string>();
			bonus = 0;
			foreach (var a in cfg.Achievements)
			{
				if (!a.Enabled || done.Contains(a.Id)) continue;
				if (ProgressionConfig.IsMatchGoal(a.Goal))
				{
					if (!a.Covers(track)) continue;
					bestMatches ??= BestMatches(c, account);
				}
				if (GoalValue(a, rows, bestMatches) < Math.Max(1, a.Count)) continue;
				Exec(c, "INSERT INTO achievements(account_id, id, unlocked) VALUES(@a, @i, @t)", ("@a", account), ("@i", a.Id), ("@t", Now()));
				unlocked.Add(a.Id);
				bonus += Math.Max(0, a.Xp);
			}
			if (bonus > 0)
			{
				AddProgress(c, account, track, 0, 0, 0, 0, 0, bonus);
				AddProgress(c, account, ProgressionConfig.GeneralTrack, 0, 0, 0, 0, 0, bonus);
			}
			return unlocked;
		}

		/// <summary>Niveaux (général et des 14 pistes) et succès d'un compte.</summary>
		public ProgressView Progress(long account) => Run(c => ReadProgress(c, account));

		private ProgressView ReadProgress(SqliteConnection c, long account)
		{
			var cfg = Progression();
			var rows = TrackRows(c, account).ToDictionary(r => r.Track);
			LevelView View(string track)
			{
				rows.TryGetValue(track, out var r);
				var (level, into, next) = cfg.Levels.Of(r?.Xp ?? 0);
				int sep = track.IndexOf(':');
				return new LevelView
				{
					Track = track, Mode = sep < 0 ? null : track.Substring(0, sep), Legends = sep >= 0 && track.Substring(sep + 1) == ProgressionConfig.Legends,
					Level = level, Xp = r?.Xp ?? 0, Into = into, Next = next, Matches = r?.Matches ?? 0, Wins = r?.Wins ?? 0,
					Kills = r?.Kills ?? 0, Damage = r?.Damage ?? 0,
				};
			}
			var view = new ProgressView { General = View(ProgressionConfig.GeneralTrack) };
			foreach (var t in ProgressionConfig.AllTracks()) view.Tracks.Add(View(t));
			var unlocked = Query(c, "SELECT id, unlocked FROM achievements WHERE account_id = @a", r => (r.GetString(0), r.GetInt64(1)), ("@a", account)).ToDictionary(x => x.Item1, x => x.Item2);
			var trackRows = rows.Values.Where(r => r.Track != ProgressionConfig.GeneralTrack).ToList();
			var bestMatches = BestMatches(c, account);
			foreach (var a in cfg.Achievements)
			{
				unlocked.TryGetValue(a.Id, out long at);
				if (!a.Enabled && at == 0) continue;
				bool secret = a.Hidden && at == 0;
				view.Achievements.Add(new AchievementView
				{
					Id = a.Id, Name = secret ? null : a.Name, Description = secret ? null : a.Description, Mode = a.Mode, Style = a.Style, Goal = a.Goal,
					Count = Math.Max(1, a.Count), Progress = Math.Min(Math.Max(1, a.Count), GoalValue(a, trackRows, bestMatches)), Xp = a.Xp, Hidden = a.Hidden, Unlocked = at,
				});
			}
			return view;
		}
	}
}
