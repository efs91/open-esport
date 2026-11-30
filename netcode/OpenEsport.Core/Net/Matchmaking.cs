using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using LiteNetLib;

namespace OpenEsport.Core
{
	/// <summary>
	/// Protocole entre le jeu et le service de matchmaking (toujours allumé, local ou en ligne). Messages UDP « hors connexion » en texte :
	/// demande <c>MM?|version|taille d'équipe</c> ; réponses <c>MM!OK|hôte|port|humains|requis|taille d'équipe</c>, <c>MM!WAIT|message</c>,
	/// <c>MM!ERR|message</c>. Le jeu répète sa demande chaque seconde jusqu'à recevoir OK : le service lance au besoin un serveur de partie
	/// (dans un conteneur Docker) et répond WAIT tant qu'il n'est pas prêt.
	/// </summary>
	public static class Matchmaking
	{
		public const int DefaultPort = 27000;
		public const string RequestTag = "MM?";
		public const string ReplyTag = "MM!";

		/// <summary>Nom du mode de jeu pour une taille d'équipe : sert aussi à nommer les conteneurs (jamais de nom anonyme).</summary>
		public static string ModeName(int teamSize) => teamSize switch { 1 => "solo", 2 => "duo", 3 => "trio", 4 => "quad", _ => "quint" };

		public static string ModeLabel(int teamSize) => teamSize switch { 1 => "Solo", 2 => "Équipe de 2", 3 => "Équipe de 3", 4 => "Équipe de 4", _ => "Équipe de 5" };

		public static string BuildRequest(int teamSize) => BuildRequest(GameMode.BattleRoyale, teamSize);

		/// <summary>Demande de partie : <c>MM?|version|taille d'équipe|mode|membres du groupe</c> (le mode est l'identifiant court : br, dm, tdm, ctf, sab, ctl).</summary>
		public static string BuildRequest(GameMode mode, int teamSize, int party = 1, string tournament = null) => $"{RequestTag}|{Protocol.Version}|{teamSize}|{Modes.Get(mode).Key}|{party}" + (string.IsNullOrEmpty(tournament) ? "" : "|T" + tournament);

		/// <summary>
		/// Parties en ligne (écran du choix du mode) : demande <c>MML?</c> ; réponse <c>MM!LIVE|groupe;groupe…</c>, un groupe par mode et taille d'équipe :
		/// <c>mode:taille:parties en cours:salle,salle…</c>, chaque salle d'attente occupée étant <c>joueurs/requis/places/compte à rebours (s, 0 = pas lancé)</c>.
		/// Un ancien service ignore la demande (elle ne commence pas par « MM? »).
		/// </summary>
		public const string LiveTag = "MML?";

		public static string FormatLive(IEnumerable<LiveGroup> groups)
		{
			var sb = new StringBuilder(ReplyTag + "LIVE|");
			bool first = true;
			foreach (var g in groups)
			{
				var part = new StringBuilder($"{Modes.Get(g.Mode).Key}:{g.TeamSize}:{g.Running}:");
				for (int i = 0; i < g.Lobbies.Count && i < 6; i++)
				{
					var l = g.Lobbies[i];
					if (i > 0) part.Append(',');
					part.Append(string.Format(CultureInfo.InvariantCulture, "{0}/{1}/{2}/{3}", l.Humans, l.Needed, l.Max, l.Countdown));
				}
				if (sb.Length + part.Length > 1100) break;      // un seul datagramme
				if (!first) sb.Append(';');
				sb.Append(part); first = false;
			}
			return sb.ToString();
		}

		/// <summary>Lit une réponse <c>MM!LIVE</c> ; null si ce n'en est pas une.</summary>
		public static List<LiveGroup> ParseLive(string text)
		{
			string head = ReplyTag + "LIVE|";
			if (text == null || !text.StartsWith(head, StringComparison.Ordinal)) return null;
			var list = new List<LiveGroup>();
			foreach (var part in text.Substring(head.Length).Split(';', StringSplitOptions.RemoveEmptyEntries))
			{
				var f = part.Split(':');
				if (f.Length < 3 || !Modes.TryParse(f[0], out var mode) || !int.TryParse(f[1], out int ts) || !int.TryParse(f[2], out int running)) continue;
				var g = new LiveGroup { Mode = mode, TeamSize = ts, Running = running };
				if (f.Length >= 4)
					foreach (var l in f[3].Split(',', StringSplitOptions.RemoveEmptyEntries))
					{
						var n = l.Split('/');
						if (n.Length >= 4 && int.TryParse(n[0], out int h) && int.TryParse(n[1], out int need) && int.TryParse(n[2], out int max) && int.TryParse(n[3], out int cd))
							g.Lobbies.Add(new LiveLobby { Humans = h, Needed = need, Max = max, Countdown = cd });
					}
				list.Add(g);
			}
			return list;
		}
	}

	/// <summary>Une salle d'attente occupée : joueurs présents, joueurs requis pour lancer, places, compte à rebours (s ; 0 = pas encore lancé).</summary>
	public struct LiveLobby { public int Humans, Needed, Max, Countdown; }

	/// <summary>Parties d'un mode et d'une taille d'équipe : nombre de parties en cours et salles d'attente où quelqu'un attend.</summary>
	public sealed class LiveGroup
	{
		public GameMode Mode;
		public int TeamSize, Running;
		public readonly List<LiveLobby> Lobbies = new List<LiveLobby>();
	}

	/// <summary>Côté jeu : demande toutes les 2 s au matchmaking les parties en ligne (écran du choix du mode). <see cref="Groups"/> reste null tant qu'il n'a pas répondu.</summary>
	public sealed class MatchmakerLiveClient : IDisposable
	{
		private readonly EventBasedNetListener _listener = new EventBasedNetListener();
		private readonly NetManager _net;
		private IPEndPoint _target;
		private double _nextSend;
		private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

		public List<LiveGroup> Groups { get; private set; }
		/// <summary>Instant (s, horloge de ce client) de la dernière réponse : les comptes à rebours s'en déduisent entre deux réponses.</summary>
		public double ReceivedAt { get; private set; }
		public double Now => _clock.Elapsed.TotalSeconds;

		public MatchmakerLiveClient()
		{
			_net = new NetManager(_listener) { UnconnectedMessagesEnabled = true, UnsyncedEvents = false };
			_listener.NetworkReceiveUnconnectedEvent += OnReply;
		}

		public void Start(string host, int port)
		{
			try { _target = NetUtils.MakeEndPoint(host, port); } catch (Exception) { _target = null; return; }
			if (!_net.IsRunning) _net.Start();
		}

		public void Poll()
		{
			if (_target == null) return;
			_net.PollEvents();
			if (Now < _nextSend) return;
			_nextSend = Now + 2.0;
			var bytes = Encoding.ASCII.GetBytes(Matchmaking.LiveTag);
			_net.SendUnconnectedMessage(bytes, 0, bytes.Length, _target);
		}

		private void OnReply(IPEndPoint remote, NetPacketReader reader, UnconnectedMessageType type)
		{
			string text;
			try { text = Encoding.UTF8.GetString(reader.RawData, reader.UserDataOffset, reader.UserDataSize); }
			catch (Exception) { return; }
			var groups = Matchmaking.ParseLive(text);
			if (groups == null) return;
			Groups = groups; ReceivedAt = Now;
		}

		public void Dispose() { _net.Stop(); }
	}

	public enum MatchmakingState { Idle, Searching, Found, Failed }

	/// <summary>Côté jeu : demande une partie au service de matchmaking et attend l'adresse du serveur à rejoindre. À faire tourner avec <see cref="Poll"/> à chaque image.</summary>
	public sealed class MatchmakerClient : IDisposable
	{
		private readonly EventBasedNetListener _listener = new EventBasedNetListener();
		private readonly NetManager _net;
		private IPEndPoint _target;
		private int _teamSize, _party = 1;
		private string _tournament;
		private GameMode _mode = GameMode.BattleRoyale;
		private double _nextSend, _startedAt;
		private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

		public MatchmakingState State { get; private set; } = MatchmakingState.Idle;
		/// <summary>Serveur à rejoindre (quand <see cref="State"/> = Found).</summary>
		public string Host { get; private set; }
		public int ServerPort { get; private set; }
		/// <summary>Dernier message du service, à afficher au joueur.</summary>
		public string Message { get; private set; } = "";
		public int Humans, Needed;
		/// <summary>Abandon si aucune réponse utile au bout de ce délai (s).</summary>
		public double TimeoutSeconds = 120;

		public MatchmakerClient()
		{
			_net = new NetManager(_listener) { UnconnectedMessagesEnabled = true, UnsyncedEvents = false };
			_listener.NetworkReceiveUnconnectedEvent += OnReply;
		}

		public void Start(string host, int port, int teamSize) => Start(host, port, GameMode.BattleRoyale, teamSize);

		public void Start(string host, int port, GameMode mode, int teamSize, int party = 1, string tournament = null)
		{
			_party = Math.Max(1, party); _tournament = tournament;
			_mode = mode;
			_teamSize = teamSize;
			try { _target = NetUtils.MakeEndPoint(host, port); }
			catch (Exception e) { State = MatchmakingState.Failed; Message = "Adresse du matchmaking invalide : " + e.Message; return; }
			if (!_net.IsRunning) _net.Start();
			State = MatchmakingState.Searching;
			Message = "Recherche d'une partie…";
			_startedAt = _clock.Elapsed.TotalSeconds;
			_nextSend = 0;
		}

		public void Cancel() { State = MatchmakingState.Idle; }

		public void Poll()
		{
			_net.PollEvents();
			if (State != MatchmakingState.Searching) return;
			double now = _clock.Elapsed.TotalSeconds;
			if (now - _startedAt > TimeoutSeconds) { State = MatchmakingState.Failed; Message = "Le service de matchmaking ne répond pas (ou aucun serveur n'a pu démarrer)."; return; }
			if (now >= _nextSend)
			{
				_nextSend = now + 1.0;
				var bytes = Encoding.UTF8.GetBytes(Matchmaking.BuildRequest(_mode, _teamSize, _party, _tournament));
				_net.SendUnconnectedMessage(bytes, 0, bytes.Length, _target);
			}
		}

		private void OnReply(IPEndPoint remote, NetPacketReader reader, UnconnectedMessageType type)
		{
			if (State != MatchmakingState.Searching) return;
			string text;
			try { text = Encoding.UTF8.GetString(reader.RawData, reader.UserDataOffset, reader.UserDataSize); }
			catch (Exception) { return; }
			if (!text.StartsWith(Matchmaking.ReplyTag, StringComparison.Ordinal)) return;
			var parts = text.Substring(Matchmaking.ReplyTag.Length).Split('|');
			switch (parts[0])
			{
				case "OK" when parts.Length >= 6:
					Host = parts[1];
					ServerPort = int.Parse(parts[2]);
					int.TryParse(parts[3], out Humans); int.TryParse(parts[4], out Needed);
					Message = "Partie trouvée";
					State = MatchmakingState.Found;
					break;
				case "WAIT": Message = parts.Length > 1 ? parts[1] : "En attente…"; break;
				case "ERR": Message = parts.Length > 1 ? parts[1] : "Erreur du matchmaking"; State = MatchmakingState.Failed; break;
			}
		}

		public void Dispose() { _net.Stop(); }
	}
}
