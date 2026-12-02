using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OpenEsport.Accounts;
using Xunit;

namespace OpenEsport.Tests
{
	/// <summary>ManageComp de poche : une poule de trois (alice, bob, carol : matchs 1-2, 1-3, 2-3), puis un tableau vide et le classement.</summary>
	internal sealed class FakePoolOfThree : HttpMessageHandler
	{
		private int _players, _current;
		private static readonly string[] Kinds = { "checkin", "pool_allocator", "pool_supervisor", "table", "classification" };
		private static readonly (int a, int b)[] Pairs = { (1, 2), (1, 3), (2, 3) };
		private static readonly string[] Names = { "", "alice", "bob", "carol" };
		/// <summary>Score saisi de chaque participant de chaque match (vide : à jouer).</summary>
		private readonly Dictionary<(int match, int fencer), string> _scores = new Dictionary<(int, int), string>();
		public readonly List<string> Statuses = new List<string>();

		private static HttpResponseMessage Json(object o, HttpStatusCode code = HttpStatusCode.OK) => new HttpResponseMessage(code) { Content = new StringContent(JsonSerializer.Serialize(o), System.Text.Encoding.UTF8, "application/json") };
		private object Schedule() => new { current = _current, stages = Kinds.Select((k, i) => new { index = i, kind = k }) };
		private bool PoolOver => Enumerable.Range(0, Pairs.Length).All(m => _scores.ContainsKey((m, Pairs[m].a)));

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
		{
			string path = req.RequestUri.AbsolutePath, body = req.Content == null ? "" : await req.Content.ReadAsStringAsync();
			if (path == "/api/contests" && req.Method == HttpMethod.Post) return Json(new { id = "p3" }, HttpStatusCode.Created);
			if (path.EndsWith("/checkin/fencers") && req.Method == HttpMethod.Post) { _players++; return Json(new { fencers = Enumerable.Range(1, _players).Select(i => new { reference = i }) }, HttpStatusCode.Created); }
			if (path.EndsWith("/schedule")) return Json(Schedule());
			if (path.EndsWith("/next"))
			{
				if (_current == 2 && !PoolOver) return Json(new { error = "la phase en cours n'est pas terminée" }, HttpStatusCode.BadRequest);
				_current++;
				return Json(Schedule());
			}
			if (path.EndsWith("/stages/2") && req.Method == HttpMethod.Get)
				return Json(new { data = new { pools = new[] { new { index = 0, matches = Pairs.Select((p, m) => new { index = m, opponents = new[] {
					new { reference = p.a, name = Names[p.a], score = _scores.GetValueOrDefault((m, p.a), "") },
					new { reference = p.b, name = Names[p.b], score = _scores.GetValueOrDefault((m, p.b), "") } } }) } } } });
			if (path.EndsWith("/stages/3") && req.Method == HttpMethod.Get) return Json(new { data = new { displayed = 0, drawing = new { cells = Array.Empty<object>() } } });
			if (req.Method == HttpMethod.Post && path.EndsWith("/stages/2"))
			{
				var d = JsonDocument.Parse(body).RootElement;
				string action = d.GetProperty("action").GetString();
				int f = d.TryGetProperty("fencer", out var fe) ? fe.GetInt32() : 0;
				if (action == "score") _scores[(d.GetProperty("match").GetInt32(), f)] = d.GetProperty("value").GetString();
				if (action == "status")
				{
					// abandon : ses matchs restants sont perdus, ses adversaires les gagnent
					Statuses.Add($"pool{d.GetProperty("pool").GetInt32()}:{f}={d.GetProperty("code").GetString()}");
					for (int m = 0; m < Pairs.Length; m++)
					{
						var (a, b) = Pairs[m];
						if ((a != f && b != f) || _scores.ContainsKey((m, a))) continue;
						_scores[(m, f)] = "A"; _scores[(m, a == f ? b : a)] = "V";
					}
				}
			}
			return Json(new { });
		}
	}

	/// <summary>Le service envoie chacun dans sa partie : jamais deux matchs à la fois pour un joueur, et les absents du lobby au départ abandonnent.</summary>
	public class TournamentDispatchTests : IDisposable
	{
		private readonly string _db = Path.Combine(Path.GetTempPath(), "oe-dispatch-" + Guid.NewGuid().ToString("N") + ".db");
		public void Dispose() { try { File.Delete(_db); } catch { } }

		private (AccountStore store, TournamentService svc, FakePoolOfThree fake, long orga, long a, long b, long c, long id) Setup()
		{
			var store = new AccountStore(_db);
			var fake = new FakePoolOfThree();
			var svc = new TournamentService(store, new ManageCompApi(new HttpClient(fake), "http://fake", "clef"));
			long Make(string l) => store.CreateAccount(l, new byte[] { 1 }, new byte[] { 1 }, 1);
			long orga = Make("orga"), a = Make("alice"), b = Make("bob"), c = Make("carol");
			var t = svc.Create(orga, "Poule de trois", DateTimeOffset.UtcNow.AddHours(2).ToUnixTimeSeconds(), 0, 20, "duel", 1, 10).Result;
			Assert.Null(t.Error);
			foreach (var (acc, login) in new[] { (a, "alice"), (b, "bob"), (c, "carol") }) Assert.Null(svc.Join(t.Id, acc, login).Result.Error);
			return (store, svc, fake, orga, a, b, c, t.Id);
		}

		private static JsonElement Me(object race) => JsonDocument.Parse(JsonSerializer.Serialize(race)).RootElement;

		[Fact]
		public async Task Poule_de_trois_le_troisieme_attend_que_son_adversaire_ait_fini()
		{
			var (_, svc, _, orga, a, b, c, id) = Setup();
			foreach (var p in new[] { a, b, c }) svc.Room.Seen(id, p);
			Assert.Null((await svc.Start(id, orga)).Error);

			var ma = Me(await svc.MyRace(id, a)); var mb = Me(await svc.MyRace(id, b)); var mc = Me(await svc.MyRace(id, c));
			Assert.True(ma.GetProperty("ready").GetBoolean()); Assert.Equal("p0m0", ma.GetProperty("match").GetString());
			Assert.True(mb.GetProperty("ready").GetBoolean()); Assert.Equal("p0m0", mb.GetProperty("match").GetString());
			Assert.False(mc.GetProperty("ready").GetBoolean());                      // son match contre alice attend : alice joue contre bob
			Assert.Equal("alice", mc.GetProperty("opponent").GetString());

			svc.Room.ReportLive(new[] { new LiveGame { Tournament = id, Match = "p0m0", Phase = 1 } });
			Assert.False(Me(await svc.MyRace(id, c)).GetProperty("ready").GetBoolean());

			Assert.Null((await svc.ReportMatch(id, "p0m0", 10, 4)).Error);
			svc.Room.ReportLive(new[] { new LiveGame { Tournament = id, Match = "p0m0", Phase = 2 } });       // partie finie, serveur encore ouvert
			ma = Me(await svc.MyRace(id, a)); mb = Me(await svc.MyRace(id, b)); mc = Me(await svc.MyRace(id, c));
			Assert.True(ma.GetProperty("ready").GetBoolean()); Assert.Equal("p0m1", ma.GetProperty("match").GetString());
			Assert.True(mc.GetProperty("ready").GetBoolean()); Assert.Equal("p0m1", mc.GetProperty("match").GetString());
			Assert.False(mb.GetProperty("ready").GetBoolean());                      // bob contre carol : carol joue contre alice
			Assert.Equal("p0m2", mb.GetProperty("match").GetString());
		}

		[Fact]
		public async Task Absent_du_lobby_au_depart_compte_comme_abandon()
		{
			var (store, svc, fake, orga, a, b, c, id) = Setup();
			svc.Room.Seen(id, a); svc.Room.Seen(id, b);                              // carol n'est pas dans le lobby
			Assert.Null((await svc.Start(id, orga)).Error);
			Assert.Equal(new[] { "pool0:3=A" }, fake.Statuses);
			Assert.Contains("carol", store.Tournament(id).Note);
			Assert.Null(await svc.MyRace(id, c));                                    // plus rien à jouer
			var ma = Me(await svc.MyRace(id, a));
			Assert.True(ma.GetProperty("ready").GetBoolean()); Assert.Equal("bob", ma.GetProperty("opponent").GetString());
		}

		[Fact]
		public async Task Pas_assez_de_presents_dans_le_lobby_le_depart_est_refuse()
		{
			var (store, svc, _, orga, a, _, _, id) = Setup();
			svc.Room.Seen(id, a);
			var r = await svc.Start(id, orga);
			Assert.Contains("lobby", r.Error);
			Assert.Equal("open", store.Tournament(id).State);
		}
	}
}
