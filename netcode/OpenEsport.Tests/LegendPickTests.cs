using System.Linq;
using OpenEsport.Core;
using OpenEsport.Server;
using Xunit;

namespace OpenEsport.Tests
{
	/// <summary>
	/// Choix des légendes entre la salle d'attente et le départ : une légende au plus une fois par équipe, prise bloquée pour les coéquipiers,
	/// changement et annulation, compte à rebours ramené à 10 s quand les vrais joueurs ont choisi (les bots choisissent alors), hasard pour ceux qui n'ont pas choisi.
	/// </summary>
	[Collection("Network")]
	public class LegendPickTests
	{
		private static ServerPlayer SP(Rig rig, Rig.Bot b) => rig.Server.GetPlayer(b.C.PlayerId);

		private static ServerPlayer[] All(Rig rig)
		{
			ServerPlayer[] all = null;
			rig.OnServer(() => all = Enumerable.Range(0, 128).Select(i => rig.Server.GetPlayer(i)).Where(p => p != null).ToArray());
			return all;
		}

		private static void AssertUniquePerTeam(Rig rig)
		{
			var all = All(rig);
			Assert.All(all, p => Assert.True(Legends.Valid(p.Legend), $"{p.Name} sans légende"));
			foreach (var team in all.GroupBy(p => p.Team))
				Assert.True(team.Select(p => p.Legend).Distinct().Count() == team.Count(), $"équipe {team.Key} : " + string.Join(", ", team.Select(p => $"{p.Name}={(LegendId)p.Legend}")));
		}

		private static void Pick(Rig rig, Rig.Bot b, LegendId id) { b.C.SendCommand(CommandType.PickLegend, (byte)id); rig.Run(0.15); }

		[Fact]
		public void A_Legend_Taken_By_A_Teammate_Is_Locked_And_The_Countdown_Shortens_When_All_Players_Chose()
		{
			using var rig = new Rig(o => { o.Royale = true; o.Legends = true; o.MinPlayers = 2; o.LobbyCountdown = 0.3f; o.LegendPickSeconds = 30f; o.LegendPickFinalSeconds = 1.5f; o.FillBots = true; o.Match.MaxPlayers = 10; o.Match.TeamSize = 5; o.EndLinger = 100f; });
			var a = rig.Connect("A", legend: (byte)LegendId.Vesper); var b = rig.Connect("B", legend: (byte)LegendId.Vesper);
			Assert.True(rig.WaitPlaying(a)); Assert.True(rig.WaitPlaying(b));
			Assert.True(rig.WaitUntil(() => { rig.Run(0.1); return rig.Server.Phase == MatchPhase.Picking; }, 5), "phase de choix");
			Assert.Equal(SP(rig, a).Team, SP(rig, b).Team);
			Assert.Equal(0, SP(rig, a).Legend);                                       // la légende demandée avant la partie ne compte plus
			Assert.True(All(rig).Count(p => p.IsBot) > 0, "les bots sont là pendant le choix");
			Assert.All(All(rig).Where(p => p.IsBot), p => Assert.Equal(0, p.Legend));

			Pick(rig, a, LegendId.Vesper);
			Pick(rig, b, LegendId.Vesper);                                            // prise par A : refusée
			Assert.Equal((byte)LegendId.Vesper, SP(rig, a).Legend);
			Assert.Equal(0, SP(rig, b).Legend);
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return b.C.Roster.Any(r => r.Id == a.C.PlayerId && r.Legend == (byte)LegendId.Vesper); }, 2), "B voit le choix de A");

			Pick(rig, a, LegendId.Kestrel);                                           // A change : Vesper redevient libre
			Assert.Equal((byte)LegendId.Kestrel, SP(rig, a).Legend);
			a.C.SendCommand(CommandType.PickLegend, 0); rig.Run(0.15);                // A annule
			Assert.Equal(0, SP(rig, a).Legend);
			Assert.Equal(MatchPhase.Picking, rig.Server.Phase);

			Pick(rig, b, LegendId.Vesper);
			Assert.Equal(MatchPhase.Picking, rig.Server.Phase);                       // A n'a pas encore choisi
			Assert.True(All(rig).Where(p => p.IsBot).All(p => p.Legend == 0), "les bots attendent les joueurs");
			Pick(rig, a, LegendId.Tether);
			// tous les joueurs ont choisi : les bots choisissent, le compte à rebours passe de ~28 s à 1,5 s (10 s en vrai), puis la partie démarre
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return All(rig).Where(p => p.IsBot).All(p => p.Legend != 0); }, 2), "les bots choisissent après les joueurs");
			Assert.Equal(MatchPhase.Picking, rig.Server.Phase);
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return a.C.Match.Countdown > 0 && a.C.Match.Countdown <= 2; }, 2), $"compte à rebours raccourci : {a.C.Match.Countdown}");
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return rig.Server.Phase == MatchPhase.Playing; }, 3), "départ à la fin du compte à rebours raccourci");
			Assert.Equal((byte)LegendId.Tether, SP(rig, a).Legend);
			Assert.Equal((byte)LegendId.Vesper, SP(rig, b).Legend);
			AssertUniquePerTeam(rig);
		}

		[Fact]
		public void Players_Who_Did_Not_Choose_Get_A_Free_Legend_When_The_Countdown_Ends()
		{
			using var rig = new Rig(o => { o.Royale = true; o.Legends = true; o.MinPlayers = 3; o.LobbyCountdown = 0.3f; o.LegendPickSeconds = 1.5f; o.FillBots = true; o.Match.MaxPlayers = 10; o.Match.TeamSize = 5; o.EndLinger = 100f; });
			var a = rig.Connect("A"); var b = rig.Connect("B"); var c = rig.Connect("C");
			Assert.True(rig.WaitPlaying(a)); Assert.True(rig.WaitPlaying(b)); Assert.True(rig.WaitPlaying(c));
			Assert.True(rig.WaitUntil(() => { rig.Run(0.1); return rig.Server.Phase == MatchPhase.Picking; }, 5), "phase de choix");
			Pick(rig, a, LegendId.Halden);
			Assert.True(b.C.MatchKnown && b.C.Match.Phase == MatchPhase.Picking && b.C.Match.Countdown > 0, "le compte à rebours est affiché");
			rig.Run(1.0);
			Assert.Equal(MatchPhase.Picking, rig.Server.Phase);                       // B et C n'ont pas choisi : on attend la fin du compte à rebours
			Assert.True(rig.WaitUntil(() => { rig.Run(0.1); return rig.Server.Phase == MatchPhase.Playing; }, 3), "fin du compte à rebours");
			Assert.Equal((byte)LegendId.Halden, SP(rig, a).Legend);
			AssertUniquePerTeam(rig);
		}

		[Fact]
		public void The_Last_Free_Legend_Goes_To_The_Player_Who_Did_Not_Choose()
		{
			using var rig = new Rig(o => { o.Royale = true; o.Legends = true; o.MinPlayers = 5; o.LobbyCountdown = 0.3f; o.LegendPickSeconds = 2f; o.LegendPickFinalSeconds = 10f; o.FillBots = false; o.Match.MaxPlayers = 5; o.Match.TeamSize = 5; o.EndLinger = 100f; });
			var p = Enumerable.Range(0, 5).Select(i => rig.Connect("J" + i)).ToArray();
			Assert.All(p, x => Assert.True(rig.WaitPlaying(x)));
			Assert.True(rig.WaitUntil(() => { rig.Run(0.1); return rig.Server.Phase == MatchPhase.Picking; }, 5), "phase de choix");
			Pick(rig, p[0], LegendId.Vesper); Pick(rig, p[1], LegendId.Halden); Pick(rig, p[2], LegendId.Kestrel); Pick(rig, p[3], LegendId.Tether);
			Assert.True(rig.WaitUntil(() => { rig.Run(0.1); return rig.Server.Phase == MatchPhase.Playing; }, 4));
			Assert.Equal((byte)LegendId.Solace, SP(rig, p[4]).Legend);
			AssertUniquePerTeam(rig);
		}
	}
}
