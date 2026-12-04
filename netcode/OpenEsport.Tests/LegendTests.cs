using System;
using System.Linq;
using OpenEsport.Core;
using Xunit;

namespace OpenEsport.Tests
{
	/// <summary>Les légendes : capacités tactiques et ultimes, avec un vrai serveur et de vrais clients en local.</summary>
	[Collection("Network")]
	public class LegendTests
	{
		private static Rig Make(bool legends = true) => new Rig(o => { o.Match.TeamSize = 1; o.Legends = legends; });

		private static OpenEsport.Server.ServerPlayer SP(Rig rig, Rig.Bot b) => rig.Server.GetPlayer(b.C.PlayerId);

		/// <summary>Appui d'une touche pendant un court instant (la simulation déclenche sur l'appui).</summary>
		private static void Press(Rig rig, Rig.Bot b, Buttons key, double hold = 0.1)
		{
			b.Buttons |= key; rig.Run(hold); b.Buttons &= ~key; rig.Run(0.05);
		}

		private static void FullUltimate(Rig rig, Rig.Bot b) => rig.OnServer(() => { var p = SP(rig, b); p.State.UltCharge = 1f; p.KeptUlt = 1f; });

		[Fact]
		public void Without_Legends_The_Chosen_Legend_Is_Ignored_And_Keys_Do_Nothing()
		{
			using var rig = Make(legends: false);
			var a = rig.Connect("A", legend: (byte)LegendId.Vesper);
			Assert.True(rig.WaitPlaying(a));
			rig.Run(0.3);
			Assert.Equal(0, SP(rig, a).Legend);
			Press(rig, a, Buttons.Tactical);
			Assert.Equal(0f, SP(rig, a).State.PhaseLeft);
		}

		[Fact]
		public void The_Chosen_Legend_Is_Played_And_Shared_In_The_Roster_Or_One_Is_Picked()
		{
			using var rig = Make();
			var a = rig.Connect("A", legend: (byte)LegendId.Halden);
			var b = rig.Connect("B");
			Assert.True(rig.WaitPlaying(a)); Assert.True(rig.WaitPlaying(b));
			rig.Run(0.4);
			Assert.Equal((byte)LegendId.Halden, SP(rig, a).Legend);
			Assert.True(Legends.Valid(SP(rig, b).Legend), "sans choix : une légende au hasard");
			Assert.True(rig.WaitUntil(() => b.C.Roster.Any(r => r.Id == a.C.PlayerId && r.Legend == (byte)LegendId.Halden), 2));
			Assert.Equal((byte)LegendId.Halden, a.C.Predicted.Legend);                // le client prédit avec sa légende
		}

		[Fact]
		public void Vesper_In_The_Void_Cannot_Be_Hurt_Nor_Shoot_Then_Recharges()
		{
			using var rig = Make();
			var a = rig.Connect("Vesper", legend: (byte)LegendId.Vesper); var b = rig.Connect("Tireur", legend: (byte)LegendId.Halden);
			Assert.True(rig.WaitPlaying(a)); Assert.True(rig.WaitPlaying(b));
			rig.Teleport(a, new Vec3(0, 0, -10)); rig.Teleport(b, new Vec3(0, 0, 0));
			rig.Give(b, ItemIds.Ak); rig.Give(b, ItemIds.AmmoRifle, 60);
			rig.Run(0.4);
			Press(rig, a, Buttons.Tactical);
			rig.Run(Legends.F("legend.vesper.phaseDelay") + 0.1);
			Assert.True(LegendSim.PhaseActive(SP(rig, a).State), "dans le vide après le délai");
			var seen = new System.Collections.Generic.List<InterpolatedEntity>();
			Assert.True(rig.WaitUntil(() => { b.C.Tick(0, 0, Buttons.None, 0, 0, 0); b.C.SampleEntities(seen); return seen.Any(e => e.Id == a.C.PlayerId && (e.Fx & (byte)LegendFx.Phase) != 0); }, 1.5), "les autres voient l'effet");
			float hp = SP(rig, a).Health;
			b.Pitch = MathF.Atan2(1.0f - 1.6f, 10f);
			b.Buttons = Buttons.Fire;
			rig.Run(0.8);
			b.Buttons = Buttons.None;
			Assert.Equal(hp, SP(rig, a).Health);
			Assert.Equal(0, SP(rig, a).State.TacCharges);
			Assert.True(SP(rig, a).State.TacCd > 15f, "la tactique se recharge");
		}

		[Fact]
		public void Halden_Dome_Stops_Bullets()
		{
			using var rig = Make();
			var h = rig.Connect("Halden", legend: (byte)LegendId.Halden); var s = rig.Connect("Tireur", legend: (byte)LegendId.Kestrel);
			Assert.True(rig.WaitPlaying(h)); Assert.True(rig.WaitPlaying(s));
			rig.Teleport(h, new Vec3(0, 0, -15)); rig.Teleport(s, new Vec3(0, 0, 0));
			rig.Give(s, ItemIds.Ak); rig.Give(s, ItemIds.AmmoRifle, 60);
			rig.Run(0.4);
			h.Pitch = -1.3f;                                                   // la cartouche tombe à ses pieds
			Press(rig, h, Buttons.Tactical);
			Assert.True(rig.WaitUntil(() => h.C.Gadgets.Any(g => g.Kind == GadgetKind.Dome), 3), "le dôme se déploie");
			rig.Run(0.2);
			float before = SP(rig, h).Health + SP(rig, h).Shield;
			s.Pitch = MathF.Atan2(1.0f - 1.6f, 15f);
			s.Buttons = Buttons.Fire;
			rig.Run(1.0);
			s.Buttons = Buttons.None;
			rig.Run(0.1);
			var dome = h.C.Gadgets.First(g => g.Kind == GadgetKind.Dome);
			Assert.True(before == SP(rig, h).Health + SP(rig, h).Shield, $"dôme {dome.Pos.X:F1},{dome.Pos.Y:F1},{dome.Pos.Z:F1} r={dome.Radius} ; Halden {SP(rig, h).State.Pos.Z:F1} ; touches {s.HitConfirms} ; vie {before} -> {SP(rig, h).Health + SP(rig, h).Shield}");
			Assert.Equal(0, s.HitConfirms);
		}

		[Fact]
		public void Vesper_Rift_Links_Two_Points_And_Teleports()
		{
			using var rig = Make();
			var a = rig.Connect("Vesper", legend: (byte)LegendId.Vesper);
			Assert.True(rig.WaitPlaying(a));
			rig.Teleport(a, new Vec3(0, 0, 0));
			rig.Run(0.3);
			FullUltimate(rig, a);
			Press(rig, a, Buttons.Ultimate);
			Assert.True(SP(rig, a).State.RiftOn, "pose de la faille");
			a.Yaw = 0f; a.Forward = 1f;                                        // vers -Z
			rig.Run(3.0);
			a.Forward = 0f;
			Assert.True(SP(rig, a).State.Pos.Z < -10f, $"a marché : {SP(rig, a).State.Pos.Z} ; faille en cours {SP(rig, a).State.RiftOn} ; chemin {SP(rig, a).State.RiftPath}");
			Press(rig, a, Buttons.Ultimate);
			Assert.True(rig.WaitUntil(() => a.C.Gadgets.Any(g => g.Kind == GadgetKind.Rift), 2), "la faille est posée");
			var end = SP(rig, a).State.Pos;
			Assert.True(end.Z < -10f, $"fin de la faille : {end.Z}");
			// retour au départ : on ressort à l'autre bout
			rig.Teleport(a, new Vec3(0.3f, 0, 3f));
			a.Yaw = 0f; a.Forward = 1f;
			Assert.True(rig.WaitUntil(() => { rig.Run(0.05); return SP(rig, a).State.Pos.Z < end.Z + 3f; }, 3), "téléporté à l'autre bout");
			a.Forward = 0f;
		}

		[Fact]
		public void Tether_Grapple_Pulls_Toward_The_Aimed_Point()
		{
			using var rig = Make();
			var t = rig.Connect("Tether", legend: (byte)LegendId.Tether);
			Assert.True(rig.WaitPlaying(t));
			rig.Teleport(t, new Vec3(0, 0, 0));
			rig.Run(0.3);
			t.Yaw = 0f; t.Pitch = -0.25f;                                      // le sol, une quinzaine de mètres devant
			Press(rig, t, Buttons.Tactical, 0.05);
			Assert.True(rig.WaitUntil(() => { rig.Run(0.1); return LegendSim.Grappling(SP(rig, t).State) || SP(rig, t).State.Pos.Z < -3f; }, 2), "le crochet vole puis accroche");
			rig.Run(1.0);
			Assert.True(SP(rig, t).State.Pos.Z < -4f, $"tiré vers l'avant : {SP(rig, t).State.Pos.Z}");
			Assert.True(SP(rig, t).State.TacCd >= Legends.F("legend.tether.grappleCooldownMin") - 1.5f);
			// la prédiction suit le serveur
			Assert.True(Vec3.Distance(t.C.Predicted.Pos, SP(rig, t).State.Pos) < 1.5f);
		}

		[Fact]
		public void Tether_Zipline_Is_Built_And_Can_Be_Ridden()
		{
			using var rig = Make();
			var t = rig.Connect("Tether", legend: (byte)LegendId.Tether);
			Assert.True(rig.WaitPlaying(t));
			rig.Teleport(t, new Vec3(0, 0, 0));
			rig.Run(0.3);
			FullUltimate(rig, t);
			t.Yaw = 0f; t.Pitch = -0.08f;                                      // le sol loin devant
			Press(rig, t, Buttons.Ultimate);
			rig.Run(0.2);
			Assert.True(SP(rig, t).State.UltAiming, "le canon est en main, rien n'est encore posé");
			Assert.DoesNotContain(t.C.Gadgets, g => g.Kind == GadgetKind.Zipline);
			Press(rig, t, Buttons.Fire);                                       // le tir confirme
			Assert.True(rig.WaitUntil(() => t.C.Gadgets.Any(g => g.Kind == GadgetKind.Zipline), 2), "la tyrolienne est posée");
			t.Pitch = 0f;
			Press(rig, t, Buttons.Interact);
			rig.Run(0.2);
			var zg = t.C.Gadgets.First(g => g.Kind == GadgetKind.Zipline);
			Assert.True(SP(rig, t).State.Zip != 0, $"câble {zg.Pos.X:F1},{zg.Pos.Y:F1},{zg.Pos.Z:F1} -> {zg.Pos2.X:F1},{zg.Pos2.Y:F1},{zg.Pos2.Z:F1} ; joueur {SP(rig, t).State.Pos.X:F1},{SP(rig, t).State.Pos.Y:F1},{SP(rig, t).State.Pos.Z:F1}");
		}

		[Fact]
		public void Halden_Strike_Hurts_Enemies_In_The_Zone()
		{
			using var rig = Make();
			var h = rig.Connect("Halden", legend: (byte)LegendId.Halden); var v = rig.Connect("Cible", legend: (byte)LegendId.Kestrel);
			Assert.True(rig.WaitPlaying(h)); Assert.True(rig.WaitPlaying(v));
			rig.Teleport(h, new Vec3(0, 0, 0)); rig.Teleport(v, new Vec3(0, 0, -12));
			rig.Run(0.3);
			FullUltimate(rig, h);
			h.Yaw = 0f; h.Pitch = -0.35f;
			Press(rig, h, Buttons.Ultimate);
			Assert.True(rig.WaitUntil(() => h.C.Gadgets.Any(g => g.Kind == GadgetKind.Strike), 3), "la balise appelle la frappe");
			var zone = h.C.Gadgets.First(g => g.Kind == GadgetKind.Strike);
			rig.Teleport(v, zone.Pos);                                         // la cible au centre de la zone
			float before = SP(rig, v).Health + SP(rig, v).Shield;
			rig.Run(Legends.F("legend.halden.strikeDelay") + Legends.F("legend.halden.strikeDuration") + 0.5);
			Assert.True(SP(rig, v).Health + SP(rig, v).Shield < before || !SP(rig, v).Alive, "la cible a été touchée");
		}

		[Fact]
		public void Solace_Drone_Heals_Teammates_Nearby()
		{
			using var rig = new Rig(o => { o.Match.TeamSize = 2; o.Legends = true; });
			var s = rig.Connect("Solace", legend: (byte)LegendId.Solace); var m = rig.Connect("Equipier", legend: (byte)LegendId.Kestrel);
			Assert.True(rig.WaitPlaying(s)); Assert.True(rig.WaitPlaying(m));
			Assert.Equal(SP(rig, s).Team, SP(rig, m).Team);
			rig.Teleport(s, new Vec3(0, 0, 0)); rig.Teleport(m, new Vec3(0, 0, -1.5f));
			rig.Run(0.3);
			rig.OnServer(() => SP(rig, m).Health = 40f);
			Press(rig, s, Buttons.Tactical);
			rig.Run(2.0);
			Assert.True(SP(rig, m).Health > 45f, $"soigné : {SP(rig, m).Health}");
		}

		[Fact]
		public void Solace_Sends_Her_Drone_On_The_Aimed_Teammate_And_It_Follows_Him()
		{
			using var rig = new Rig(o => { o.Match.TeamSize = 2; o.Legends = true; });
			var s = rig.Connect("Solace", legend: (byte)LegendId.Solace); var m = rig.Connect("Equipier", legend: (byte)LegendId.Kestrel);
			Assert.True(rig.WaitPlaying(s)); Assert.True(rig.WaitPlaying(m));
			rig.Teleport(s, new Vec3(0, 0, 0)); rig.Teleport(m, new Vec3(0, 0, -12f));
			s.Yaw = 0f; s.Pitch = 0f;                                          // Solace vise son coéquipier, 12 m devant
			rig.Run(0.3);
			rig.OnServer(() => SP(rig, m).Health = 40f);
			Press(rig, s, Buttons.Tactical);
			rig.Teleport(m, new Vec3(10f, 0, -20f));                           // il s'en va : le drone le suit
			Assert.True(rig.WaitUntil(() =>
			{
				rig.Run(0.1);
				var d = s.C.Gadgets.FirstOrDefault(g => g.Kind == GadgetKind.HealDrone);
				return d.Kind == GadgetKind.HealDrone && MathF.Abs(d.Pos.X - 10.6f) < 1.5f && MathF.Abs(d.Pos.Z + 19.4f) < 1.5f;
			}, 5), "le drone suit le coéquipier visé");
			rig.Run(1.0);
			Assert.True(SP(rig, m).Health > 45f, $"et le soigne : {SP(rig, m).Health}");
		}

		[Fact]
		public void Abilities_Survive_A_Respawn()
		{
			using var rig = Make();
			var a = rig.Connect("Kestrel", legend: (byte)LegendId.Kestrel);
			Assert.True(rig.WaitPlaying(a));
			rig.Run(0.3);
			Assert.Equal(2, SP(rig, a).State.TacCharges);
			a.Pitch = -0.3f;
			Press(rig, a, Buttons.Tactical);
			Assert.Equal(1, SP(rig, a).State.TacCharges);
			rig.Teleport(a, new Vec3(5, 0, 5));                                 // nouvel état (comme une réapparition)
			rig.Run(0.2);
			Assert.Equal((byte)LegendId.Kestrel, SP(rig, a).State.Legend);
			Assert.Equal(1, SP(rig, a).State.TacCharges);
		}
	}
}
