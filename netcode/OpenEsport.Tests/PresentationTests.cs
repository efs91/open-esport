using System.Linq;
using OpenEsport.Core;
using OpenEsport.Server;
using Xunit;

namespace OpenEsport.Tests
{
	/// <summary>Présentation avant le départ : cartes de son équipe, puis l'équipe championne (meilleur dernier résultat), puis la partie.</summary>
	[Collection("Network")]
	public class PresentationTests
	{
		[Fact]
		public void The_Best_Last_Result_Wins_Then_Kills_Then_Damage()
		{
			var won = new LastResult { Won = true, Placement = 1, Players = 20, Kills = 9, At = 100 };
			var second = new LastResult { Placement = 2, Players = 20, Kills = 15, At = 200 };      // plus récent, plus d'éliminations, mais 2e
			Assert.True(LastResult.Compare(won, second) > 0);
			Assert.True(LastResult.Compare(new LastResult { Placement = 3, Players = 60 }, new LastResult { Placement = 3, Players = 10 }) > 0);   // place relative
			Assert.True(LastResult.Compare(second, null) > 0);
			Assert.True(Champions.Pick(new[] { ("moi", (byte)4, won), ("lui", (byte)2, second), ("bot", (byte)2, (LastResult)null) }, out var best, out byte team));
			Assert.Equal("moi", best); Assert.Equal(4, team);
			Assert.False(Champions.Pick(new[] { ("bot", (byte)0, (LastResult)null) }, out _, out _));
		}

		[Fact]
		public void Team_Cards_Then_Champion_Team_Then_The_Match_Starts()
		{
			using var rig = new Rig(o => { o.Royale = true; o.MinPlayers = 2; o.LobbyCountdown = 1f; o.TeamCardsSeconds = 1f; o.ChampionSeconds = 1f; o.Match.MaxPlayers = 4; o.Match.TeamSize = 1; o.EndLinger = 100f; });
			var a = rig.Connect("A"); var b = rig.Connect("B");
			Assert.True(rig.WaitPlaying(a)); Assert.True(rig.WaitPlaying(b));
			rig.OnServer(() =>
			{
				rig.Server.GetPlayer(a.C.PlayerId).Last = new LastResult { Placement = 2, Players = 10, Kills = 12 };
				rig.Server.GetPlayer(b.C.PlayerId).Last = new LastResult { Won = true, Placement = 1, Players = 10, Kills = 3 };
			});
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return rig.Server.Phase == MatchPhase.Presenting; }, 5), "présentation");
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return a.C.MatchKnown && a.C.Match.Phase == MatchPhase.Presenting; }, 2));
			Assert.False(a.C.Match.ChampionStage);                                                  // d'abord les cartes de son équipe
			Assert.Equal(b.C.PlayerId, a.C.Match.ChampionPlayer);
			Assert.Equal(rig.Server.GetPlayer(b.C.PlayerId).Team, a.C.Match.ChampionTeam);
			Assert.Contains(a.C.Roster, r => r.Id == b.C.PlayerId);
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return a.C.Match.ChampionStage; }, 2), "puis l'équipe championne");
			Assert.Equal(MatchPhase.Presenting, rig.Server.Phase);
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return rig.Server.Phase == MatchPhase.Playing; }, 2), "puis la partie");
		}
	}
}
