using System;
using System.Collections.Generic;
using System.IO;
using OpenEsport.Accounts;
using OpenEsport.Core;
using Xunit;

namespace OpenEsport.Tests
{
	/// <summary>Cartes joueur : une par légende ou personnage et par mode, chacune avec ses statistiques ; les personnages gardent leur identifiant.</summary>
	public class PlayerCardTests : IDisposable
	{
		private readonly string _db = Path.Combine(Path.GetTempPath(), $"oe-cards-{Guid.NewGuid():N}.db");
		public void Dispose() { try { File.Delete(_db); } catch { } }

		[Fact]
		public void Each_Character_And_Legend_Has_Its_Own_Card_Per_Mode()
		{
			var store = new AccountStore(_db);
			long a = store.CreateAccount("joueur", new byte[] { 1 }, new byte[] { 1 }, 1), b = store.CreateAccount("autre", new byte[] { 1 }, new byte[] { 1 }, 1);
			var ids = store.ReplaceCharacters(a, new List<(long, string, string)> { (0, "Rouge", "{}"), (0, "Bleu", "{}") }, 0);
			long rouge = ids[0], bleu = ids[1];

			// le jeu renvoie la liste modifiée : Rouge renommé, Bleu gardé, un nouveau ; les identifiants restent
			var again = store.ReplaceCharacters(a, new List<(long, string, string)> { (rouge, "Rouge foncé", "{}"), (bleu, "Bleu", "{}"), (0, "Vert", "{}") }, 1);
			Assert.Equal(rouge, again[0]); Assert.Equal(bleu, again[1]); Assert.NotEqual(0, again[2]);
			Assert.Equal(rouge, store.ReplaceCharacters(a, new List<(string, string)> { ("Rouge foncé", "{}") }, 0) ? store.Characters(a)[0].Id : 0);   // ancien jeu : retrouvé par son nom

			MatchReport Match(string id, string mode, bool legends, int legend, long character, int kills, bool win) => new MatchReport
			{
				MatchId = id, Mode = mode, Legends = legends, PlayerCount = 10,
				Players = { new PlayerResult { AccountId = a, Placement = win ? 1 : 3, Kills = kills, Damage = 100 * kills, Legend = legend, Character = character }, new PlayerResult { AccountId = b, Placement = 2 } },
			};
			Assert.True(store.ApplyMatch(Match("1", "br", false, 0, rouge, 4, true)));
			Assert.True(store.ApplyMatch(Match("2", "br", true, (int)LegendId.Vesper, rouge, 7, false)));
			Assert.True(store.ApplyMatch(Match("3", "dm", false, 0, rouge, 2, true)));

			var classic = store.Banner(a, GameMode.BattleRoyale, false, CardSubject.OfCharacter(rouge));
			Assert.Equal("Rouge foncé", classic.Portrait.Name);
			Assert.Equal(new BannerStats(1, 4, 400), classic.Stats);
			Assert.Equal(new BannerStats(0, 7, 700), store.Banner(a, GameMode.BattleRoyale, true, "legend:vesper").Stats);
			Assert.Equal("legend", store.Banner(a, GameMode.BattleRoyale, true, "legend:vesper").Portrait.Kind);
			Assert.Equal(new BannerStats(1, 2, 200), store.Banner(a, GameMode.Deathmatch, false, CardSubject.OfCharacter(rouge)).Stats);
			Assert.Null(store.Banner(a, GameMode.BattleRoyale, false, CardSubject.OfCharacter(rouge + 999)).Subject);   // pas à lui : carte de base
		}
	}
}
