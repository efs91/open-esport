using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using OpenEsport.Core;

namespace OpenEsport.LoadTest
{
	internal static class Diagnostic
	{
		public static int Run(string[] args)
		{
			try { return RunScenario(args); }
			catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or IOException or UnauthorizedAccessException or InvalidOperationException)
			{
				Console.Error.WriteLine(e.Message);
				return 2;
			}
		}

		private static int RunScenario(string[] args)
		{
			if (Array.IndexOf(args, "--help") >= 0)
			{
				Console.WriteLine("diagnostic --world carte.world [--host 127.0.0.1] [--port 27015]");
				Console.WriteLine("diagnostic --matchmaker hôte [--matchmaker-port 27000] --world-dir dossier [--legends]");
				Console.WriteLine("Options communes : [--seconds 60] [--output diagnostic.csv] [--scenario movement|shots] [--yaw 0]");
				return 0;
			}

			string host = "127.0.0.1", worldPath = null, output = "diagnostic.csv", scenario = "movement";
			string matchmaker = null, worldDirectory = null;
			int matchmakerPort = Matchmaking.DefaultPort;
			bool directAddress = false, legends = false;
			int port = 27015, seconds = 60;
			float yaw = 0f;
			for (int i = 0; i < args.Length; i++)
			{
				string option = args[i];
				if (option == "--legends") { legends = true; continue; }
				if (++i == args.Length) throw new ArgumentException("Valeur manquante pour " + option);
				string value = args[i];
				switch (option)
				{
					case "--host": host = value; directAddress = true; break;
					case "--port": port = int.Parse(value, CultureInfo.InvariantCulture); directAddress = true; break;
					case "--world": worldPath = value; break;
					case "--matchmaker": matchmaker = value; break;
					case "--matchmaker-port": matchmakerPort = int.Parse(value, CultureInfo.InvariantCulture); break;
					case "--world-dir": worldDirectory = value; break;
					case "--seconds": seconds = int.Parse(value, CultureInfo.InvariantCulture); break;
					case "--output": output = value; break;
					case "--scenario": scenario = value; break;
					case "--yaw": yaw = float.Parse(value, CultureInfo.InvariantCulture); break;
					default: throw new ArgumentException("Option inconnue : " + option);
				}
			}
			if ((matchmaker == null ? worldPath == null || worldDirectory != null || legends :
				string.IsNullOrWhiteSpace(matchmaker) || worldDirectory == null || worldPath != null || directAddress) ||
				port is < 1 or > 65535 || matchmakerPort is < 1 or > 65535 || seconds is < 1 or > 3600 ||
				scenario is not ("movement" or "shots") || !float.IsFinite(yaw))
				throw new ArgumentException("Paramètres invalides. Voir diagnostic --help.");

			if (matchmaker != null)
			{
				if (!Directory.Exists(worldDirectory)) throw new DirectoryNotFoundException("Dossier des cartes introuvable : " + worldDirectory);
				(host, port) = FindDuel(matchmaker, matchmakerPort, legends);
				string mapKey = ServerMapQuery.Ask(host, port);
				var map = mapKey == null ? Maps.DefaultFor(GameMode.Duel) : Maps.Get(mapKey);
				if (map == null) throw new InvalidOperationException("Carte inconnue annoncée par le serveur : " + mapKey);
				worldPath = Path.Combine(worldDirectory, map.File);
				Console.WriteLine($"Duel trouvé sur {host}:{port}, carte {map.Key}.");
			}

			worldPath = Path.GetFullPath(worldPath);
			string mapDirectory = Path.GetDirectoryName(worldPath);
			var world = WorldData.LoadFile(worldPath);
			var client = new GameClient(new StaticWorld(world), world.Checksum());
			using var trace = new StreamWriter(output);
			trace.WriteLine("utc,elapsed_ms,kind,server_tick,snapshot_seq,player,ack,client_tick,ping_ms,x,y,z");
			var clock = Stopwatch.StartNew();
			void Write(string kind, uint tick, int seq, int ack, Vec3 pos) =>
				trace.WriteLine(FormattableString.Invariant(
					$"{DateTime.UtcNow:O},{clock.Elapsed.TotalMilliseconds:F3},{kind},{tick},{seq},{client.PlayerId},{ack},{client.ClientTick},{client.Ping},{pos.X:R},{pos.Y:R},{pos.Z:R}"));

			string disconnected = null;
			Exception receiveError = null;
			client.ErrorLog = error => receiveError = error;
			client.Disconnected += reason => disconnected = reason;
			client.MapChanged += change =>
			{
				string file = Maps.Get(change.Key)?.File;
				if (file == null || !File.Exists(Path.Combine(mapDirectory, file)))
					throw new IOException($"Carte annoncée introuvable : {change.Key}. Placez son fichier .world à côté de la carte initiale.");
				var next = WorldData.LoadFile(Path.Combine(mapDirectory, file));
				if (!client.SwitchWorld(new StaticWorld(next), next.Checksum()))
					throw new InvalidOperationException(client.FailReason);
			};
			client.SnapshotApplied += (tick, seq, own, ack, _) =>
				Write(own ? "authoritative" : "snapshot", tick, seq, own ? ack : -1, own ? client.Authoritative.Pos : default);
			client.EventReceived += e =>
			{
				if (e.Type == EventType.Shot && e.A == client.PlayerId) Write("shot_received", 0, -1, -1, e.Pos);
				if (e.Type == EventType.HitConfirm) Write("hit_confirm", 0, -1, -1, e.Pos);
			};

			Console.WriteLine($"Diagnostic-{scenario} → {host}:{port}. En attente de la partie (120 s max).");
			double nextTick = 0, runStart = -1;
			long actionTick = 0;
			try
			{
				client.Connect(host, port, "Diagnostic-" + scenario, token: Environment.GetEnvironmentVariable("OE_DIAGNOSTIC_TOKEN"));
				while (true)
				{
					client.Poll();
					if (receiveError != null)
						throw new InvalidOperationException($"Erreur de réception : {receiveError.Message}", receiveError);
					double now = clock.Elapsed.TotalSeconds;
					if (client.State == NetState.Failed || disconnected != null)
						throw new InvalidOperationException($"Connexion terminée : {(string.IsNullOrEmpty(client.FailReason) ? disconnected : client.FailReason)}");
					if (client.State == NetState.Playing && client.MatchKnown && client.Match.Phase == MatchPhase.Over)
						throw new InvalidOperationException("La partie s'est terminée avant la fin du scénario.");
					if (runStart >= 0 && now - runStart >= seconds) break;
					if (runStart < 0 && now >= 120) throw new InvalidOperationException("Aucune phase jouable après 120 s.");
					if (client.State == NetState.Playing && !client.SwitchingWorld && now >= nextTick)
					{
						bool playable = client.Alive && client.MatchKnown && client.Match.Phase == MatchPhase.Playing &&
							(!client.ModeKnown || client.Mode.Mode != GameMode.Duel || client.Mode.Stage == (byte)DuelStage.Round);
						if (playable && runStart < 0)
						{
							runStart = now;
							Console.WriteLine($"Joueur {client.PlayerId}, serveur à {client.TickRate} Hz. Capture : {Path.GetFullPath(output)}");
						}
						var buttons = Buttons.None;
						float strafe = 0;
						if (playable)
						{
							int phase = (int)(actionTick % (8 * client.TickRate));
							if (scenario == "movement")
							{
								strafe = phase < 2 * client.TickRate || phase >= 6 * client.TickRate ? 1f : -1f;
								if (phase == 5 * client.TickRate) buttons = Buttons.Jump;
							}
							else
							{
								if (phase % client.TickRate == 0) buttons = Buttons.Fire;
								if (client.Magazine == 0 && !client.Reloading) buttons |= Buttons.Reload;
							}
							actionTick++;
						}
						client.Tick(0, strafe, buttons, 0, yaw * MathF.PI / 180f, 0);
						if (playable) Write("predicted", 0, -1, -1, client.Predicted.Pos);
						if ((buttons & Buttons.Fire) != 0) Write("fire_pressed", 0, -1, -1, client.Predicted.Pos);
						nextTick = Math.Max(nextTick + client.Dt, now);
					}
					Thread.Sleep(1);
				}
			}
			finally { client.Disconnect(); }
			Console.WriteLine($"Capture terminée ({actionTick} commandes du scénario).");
			return 0;
		}

		private static (string Host, int Port) FindDuel(string host, int port, bool legends)
		{
			using var matchmaking = new MatchmakerClient();
			Console.WriteLine($"Recherche d'un 1 VS 1 sur {host}:{port}…");
			matchmaking.Start(host, port, GameMode.Duel, 1, legends: legends);
			string lastMessage = null;
			while (matchmaking.State == MatchmakingState.Searching)
			{
				matchmaking.Poll();
				if (matchmaking.State == MatchmakingState.Searching && lastMessage != matchmaking.Message)
				{
					lastMessage = matchmaking.Message;
					Console.WriteLine(lastMessage);
				}
				if (matchmaking.State == MatchmakingState.Searching) Thread.Sleep(20);
			}
			if (matchmaking.State != MatchmakingState.Found)
				throw new InvalidOperationException(matchmaking.Message);
			return (matchmaking.Host, matchmaking.ServerPort);
		}
	}
}
