using System;
using System.IO;
using System.Linq;
using OpenEsport.Core;
using OpenEsport.Matchmaker;
using Xunit;

namespace OpenEsport.Tests
{
	[Collection("Network")]
	public class MapRotationTests
	{
		[Fact]
		public void Frontier_V3_Is_The_Battle_Royale_Default_And_V1_Stays_Available()
		{
			Assert.Equal("frontierev3", Maps.DefaultFor(GameMode.BattleRoyale).Key);
			Assert.Equal("res://scenes/maps/FrontiereV3.tscn", Maps.DefaultFor(GameMode.BattleRoyale).Scene);
			Assert.NotNull(Maps.Get("frontiere01", GameMode.BattleRoyale));
			Assert.Null(Maps.Get("frontiere01", GameMode.Sabotage));                         // une carte ne se joue que dans son mode
			Assert.Equal("sabotage", Maps.Resolve("frontiere01", GameMode.Sabotage).Key);
			Assert.Equal("frontierev3", new MapRotation().Current(GameMode.BattleRoyale, DateTime.UtcNow).Key);
		}

		[Fact]
		public void The_Rotation_Plays_Each_Map_In_Turn_For_The_Chosen_Time()
		{
			var since = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
			var rot = MapRotation.Parse("{\"modes\":{\"br\":{\"maps\":[\"frontierev3\",\"inconnue\",\"frontiere01\"],\"every\":2,\"unit\":\"hours\",\"since\":\"2026-12-03T10:00:00Z\"}}}");
			Assert.Equal("frontierev3", rot.Current(GameMode.BattleRoyale, since.AddMinutes(30), out var until).Key);
			Assert.Equal(since.AddHours(2), until);
			Assert.Equal("frontiere01", rot.Current(GameMode.BattleRoyale, since.AddHours(3)).Key);      // la carte inconnue est ignorée
			Assert.Equal("frontierev3", rot.Current(GameMode.BattleRoyale, since.AddHours(5)).Key);
			Assert.Equal("relais", rot.Current(GameMode.Deathmatch, since).Key);                          // mode sans réglage : sa carte
			var back = MapRotation.Parse(rot.ToJson());
			Assert.Equal(2, back.For(GameMode.BattleRoyale).Every);
			Assert.Equal("hours", back.For(GameMode.BattleRoyale).Unit);
		}

		[Fact]
		public void A_Request_Can_Carry_The_Map_Of_A_Tournament_Stage()
		{
			var plain = Matchmaking.BuildRequest(GameMode.BattleRoyale, 2).Split('|');
			Assert.Null(Matchmaking.MapOf(plain));
			var t = Matchmaking.BuildRequest(GameMode.BattleRoyale, 1, 1, "5:0:1", false, "frontiere01").Split('|');
			Assert.Equal("T5:0:1", t[5]);
			Assert.NotEqual("L", t[6]);
			Assert.Equal("frontiere01", Matchmaking.MapOf(t));
			var l = Matchmaking.BuildRequest(GameMode.TeamDeathmatch, 2, 1, null, true, "relais").Split('|');
			Assert.Equal("", l[5]); Assert.Equal("L", l[6]);                                  // les légendes restent lues au même endroit
			Assert.Equal("relais", Matchmaking.MapOf(l));
		}

		[Fact]
		public void The_Matchmaker_Launches_New_Servers_On_The_Map_Of_The_Moment_Or_The_One_Imposed()
		{
			string file = Path.Combine(Path.GetTempPath(), $"oe-maps-{Guid.NewGuid():N}.json");
			File.WriteAllText(file, "{\"modes\":{\"br\":{\"maps\":[\"frontiere01\"]}}}");
			var opt = new MatchmakerOptions { MapsFile = file, Players = 8, MinPlayers = 2, PortFirst = 39500, PortLast = 39509 };
			var launcher = new InProcessLauncher();
			var svc = new MatchmakerService(opt, launcher) { Log = _ => { } };
			try
			{
				Assert.StartsWith("MM!WAIT", svc.HandleRequest(Matchmaking.BuildRequest(GameMode.BattleRoyale, 1)));
				Assert.Equal("frontiere01", launcher.Launched[0].Map);
				Assert.Contains("frontiere01.world", string.Join(" ", ServerArgsOf(launcher.Launched[0])));
				string v = Protocol.Version.ToString();
				Assert.StartsWith("MM!WAIT", svc.HandleRequest($"MM?|{v}|1|br|1|T7:0:0||M:frontierev3"));
				Assert.Equal("frontierev3", launcher.Launched[1].Map);
				Assert.StartsWith("MM!WAIT", svc.HandleRequest($"MM?|{v}|1|br|1|T7:0:1||M:sabotage"));      // carte d'un autre mode : celle du moment
				Assert.Equal("frontiere01", launcher.Launched[2].Map);
			}
			finally { svc.StopAll(); File.Delete(file); }
		}

		private static System.Collections.Generic.List<string> ServerArgsOf(ServerSpec s)
			=> new DockerLauncher { WorldFile = Path.GetFullPath("maps/frontierev3.world") }.BuildRunArgs(s);

		[Fact]
		public void The_Zone_Closes_Only_On_Playable_Places_When_The_Map_Lists_Them()
		{
			for (int seed = 1; seed <= 20; seed++)
			{
				var z = new ZoneRunner(ZonePresets.Apex(), -600, 600, -600, 600, seed, 60) { Allowed = (x, zz, r) => (x - 300) * (x - 300) + (zz - 300) * (zz - 300) <= (60 + 0.5f * r) * (60 + 0.5f * r) };
				z.Start();
				z.NextCircle(out float cx, out float cz, out float cr);
				Assert.True((cx - 300) * (cx - 300) + (cz - 300) * (cz - 300) <= (60 + 0.5f * cr) * (60 + 0.5f * cr) + 1f, $"graine {seed} : ({cx}, {cz}, {cr})");
			}
		}

		[Fact]
		public void Falling_Into_A_Ravine_Eliminates_The_Player()
		{
			var world = WorldData.CreateFlat(600);
			world.Points.Add(new MapPoint { Kind = MapPointKind.DeathFloor, Pos = new Vec3(0, world.HeightAt(0, 0) - 5f, 0) });
			using var rig = new Rig(o => { o.Royale = true; o.MinPlayers = 1; o.LobbyCountdown = 0.3f; o.FillBots = false; o.EndLinger = 100f; o.Dropship = false; }, world);
			var a = rig.Connect("A");
			Assert.True(rig.WaitPlaying(a));
			rig.Run(1.0);
			var p = rig.Server.GetPlayer(a.C.PlayerId);
			Assert.True(p.Alive);
			rig.OnServer(() => { p.State.Pos = new Vec3(p.State.Pos.X, world.HeightAt(0, 0) - 8f, p.State.Pos.Z); p.State.OnGround = true; p.State.Stance = Stance.Standing; });
			rig.Run(0.5);
			Assert.False(p.Alive);
		}
	}
}
