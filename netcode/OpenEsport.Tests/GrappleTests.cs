using System;
using OpenEsport.Core;
using Xunit;

namespace OpenEsport.Tests
{
	/// <summary>Le grappin de Tether, dans la simulation partagée (serveur et prédiction) : vol du crochet, corde, traction, balancier, lâchers.</summary>
	public class GrappleTests
	{
		private const float Dt = 1f / 60f;
		private ushort _seq = 1;

		/// <summary>Sol plat et un grand mur à <paramref name="wallDist"/> mètres devant (le joueur regarde vers -Z).</summary>
		private static (StaticWorld w, float g) World(float wallDist, float wallHeight = 14f)
		{
			var d = WorldData.CreateFlat(300);
			float g = d.HeightAt(0, 0);
			d.Boxes.Add(new Aabb(new Vec3(-20, g - 1, -wallDist - 2), new Vec3(20, g + wallHeight, -wallDist)));
			return (new StaticWorld(d), g);
		}

		private static PlayerState Tether(StaticWorld w)
		{
			var s = PlayerMovement.Spawn(new Vec3(0, 0, 0), w);
			s.Legend = (byte)LegendId.Tether;
			s.TacCharges = 1;
			return s;
		}

		private void Tick(ref PlayerState s, StaticWorld w, Buttons b = Buttons.None, float yaw = 0f, float pitch = 0f, int n = 1, int slot = 0)
		{
			for (int i = 0; i < n; i++) PlayerMovement.Step(ref s, PlayerInput.Create(_seq++, 0f, 0f, b, slot, yaw, pitch, 0), w, Dt);
		}

		private void Fire(ref PlayerState s, StaticWorld w, float yaw, float pitch)
		{
			Tick(ref s, w, Buttons.Tactical, yaw, pitch);
			Tick(ref s, w, Buttons.None, yaw, pitch);
		}

		[Fact]
		public void The_Hook_Takes_Time_To_Fly_Then_Bites_And_The_Rope_Pulls_To_The_Wall()
		{
			var (w, _) = World(15f);
			var s = Tether(w);
			Fire(ref s, w, 0f, 0.1f);
			Assert.Equal(GrapplePhase.Flying, s.GrapplePhase);                   // 15 m : pas instantané
			Assert.Equal(0, s.TacCharges);
			int ticks = 0;
			while (s.GrapplePhase == GrapplePhase.Flying && ticks++ < 60) Tick(ref s, w, pitch: 0.1f);
			Assert.Equal(GrapplePhase.Attached, s.GrapplePhase);
			Assert.InRange(ticks, 5, 20);                                        // ~0,2 s à 70 m/s
			Assert.InRange(s.GrappleAt.Z, -15.2f, -14.8f);                        // planté dans le mur
			float lo = Legends.F("legend.tether.grappleCooldownMin"), hi = Legends.F("legend.tether.grappleCooldownMax");
			Assert.InRange(s.TacCd, lo, hi - 1f);                                 // recharge selon la longueur de corde
			for (int i = 0; i < 180 && s.GrapplePhase == GrapplePhase.Attached; i++) Tick(ref s, w, pitch: 0.1f);
			Assert.NotEqual(GrapplePhase.Attached, s.GrapplePhase);              // arrivé : la corde lâche
			Assert.True(s.Pos.Z < -12f, $"tiré jusqu'au mur : {s.Pos.Z}");
		}

		[Fact]
		public void Out_Of_Rope_The_Hook_Comes_Back_With_A_Short_Cooldown()
		{
			float range = Legends.F("legend.tether.grappleRange");
			var (w, _) = World(range + 4f);
			var s = Tether(w);
			Fire(ref s, w, 0f, 0.05f);
			bool attached = false;
			for (int i = 0; i < 90; i++) { Tick(ref s, w, pitch: 0.05f); attached |= s.GrapplePhase == GrapplePhase.Attached; }
			Assert.False(attached, "le mur est au-delà de la corde");
			Assert.Equal(GrapplePhase.None, s.GrapplePhase);
			Assert.True(s.TacCd <= Legends.F("legend.tether.grappleMissCooldown"), $"petite recharge : {s.TacCd}");
			Assert.InRange(s.Pos.Z, -0.5f, 0.5f);                                // personne n'a bougé
		}

		[Fact]
		public void Crouching_Cancels_The_Pull_And_Keeps_The_Momentum()
		{
			var (w, _) = World(18f);
			var s = Tether(w);
			Fire(ref s, w, 0f, 0.15f);
			for (int i = 0; i < 40 && s.GrapplePhase != GrapplePhase.Attached; i++) Tick(ref s, w, pitch: 0.15f);
			Tick(ref s, w, pitch: 0.15f, n: 20);
			Assert.Equal(GrapplePhase.Attached, s.GrapplePhase);
			float speed = -s.Vel.Z;
			Assert.True(speed > 6f, $"lancé vers le mur : {speed}");
			Tick(ref s, w, Buttons.Crouch, pitch: 0.15f);
			Assert.Equal(GrapplePhase.Retracting, s.GrapplePhase);
			Assert.True(-s.Vel.Z > speed * 0.8f, "l'élan est gardé");
		}

		[Fact]
		public void Jumping_Right_After_The_Hook_Bites_Gives_Extra_Momentum()
		{
			float Launch(int waitTicks)
			{
				var (w, _) = World(18f);
				var s = Tether(w);
				Fire(ref s, w, 0f, 0.15f);
				for (int i = 0; i < 40 && s.GrapplePhase != GrapplePhase.Attached; i++) Tick(ref s, w, pitch: 0.15f);
				Tick(ref s, w, pitch: 0.15f, n: waitTicks);
				Tick(ref s, w, Buttons.Jump, pitch: 0.15f);
				Assert.Equal(GrapplePhase.Retracting, s.GrapplePhase);
				return MathF.Sqrt(s.Vel.X * s.Vel.X + s.Vel.Z * s.Vel.Z);
			}
			float early = Launch(2), late = Launch(50);
			Assert.True(early > 6f, $"élan bonus : {early}");
			Assert.True(early + Legends.F("legend.tether.grappleJumpBoost") * 0.5f > late, $"tôt {early}, tard {late}");
		}

		[Fact]
		public void Looking_Away_Swings_Around_The_Anchor_And_Lets_Go_Past_It()
		{
			// accroche haut sur un mur à droite, puis on regarde devant (-Z) : le balancier emmène le joueur sous le point et au-delà
			var d = WorldData.CreateFlat(300);
			float g = d.HeightAt(0, 0);
			d.Boxes.Add(new Aabb(new Vec3(-2, g + 13, -12), new Vec3(2, g + 14, -10)));          // poutre en hauteur, devant
			var w = new StaticWorld(d);
			var s = Tether(w);
			s.Vel = new Vec3(0, 0, -7f);                                                         // on court vers -Z
			float pitch = MathF.Atan2(13f - 1.6f, 10.5f);
			Fire(ref s, w, 0f, pitch);
			for (int i = 0; i < 40 && s.GrapplePhase != GrapplePhase.Attached; i++) Tick(ref s, w, pitch: pitch);
			Assert.Equal(GrapplePhase.Attached, s.GrapplePhase);
			bool released = false;
			float maxZ = 0f;
			for (int i = 0; i < 300; i++)
			{
				Tick(ref s, w, pitch: -0.3f);                                                    // on regarde devant et en bas : peu de traction
				maxZ = MathF.Min(maxZ, s.Pos.Z);
				if (s.GrapplePhase != GrapplePhase.Attached) { released = true; break; }
			}
			Assert.True(released, "la corde lâche");
			Assert.True(s.Pos.Z < -10.2f, $"passé sous le point d'accroche : {s.Pos.Z}");
			Assert.True(-s.Vel.Z > 4f, $"l'élan du balancier est gardé : {s.Vel.Z}");
		}

		[Fact]
		public void Hooked_On_A_Pole_And_Looking_Away_The_Player_Lifts_Off_Swings_And_Is_Flung_Far()
		{
			// un poteau 3 m à droite, 10 m devant ; on part à l'arrêt, on accroche à 4,5 m de haut puis on regarde à gauche
			var d = WorldData.CreateFlat(400); float g = d.HeightAt(0, 0);
			d.Boxes.Add(new Aabb(new Vec3(2.8f, g, -10.2f), new Vec3(3.2f, g + 10, -9.8f)));
			var w = new StaticWorld(d);
			var s = Tether(w);
			var to = new Vec3(3f, g + 4.5f, -9.8f) - (s.Pos + new Vec3(0, 1.6f, 0));
			float yaw = MathF.Atan2(-to.X, -to.Z), pitch = MathF.Atan2(to.Y, MathF.Sqrt(to.X * to.X + to.Z * to.Z));
			Fire(ref s, w, yaw, pitch);
			for (int i = 0; i < 40 && s.GrapplePhase != GrapplePhase.Attached; i++) Tick(ref s, w, yaw: yaw, pitch: pitch);
			Assert.Equal(GrapplePhase.Attached, s.GrapplePhase);
			float maxH = 0f; bool flying = false;
			for (int i = 0; i < 400; i++)
			{
				Tick(ref s, w, yaw: 1.5f, pitch: 0.15f);
				maxH = MathF.Max(maxH, s.Pos.Y - g);
				if (!s.OnGround) flying = true;
				if (flying && s.OnGround && s.GrapplePhase != GrapplePhase.Attached) break;
			}
			Assert.True(maxH > 3f, $"on décolle : {maxH}");
			float far = MathF.Sqrt(s.Pos.X * s.Pos.X + s.Pos.Z * s.Pos.Z);
			Assert.True(far > 20f, $"lancé loin : atterri à {far} m");
		}

		[Fact]
		public void The_Zipline_Gun_Previews_Then_Shooting_Deploys_It_And_A_Weapon_Cancels_It()
		{
			var (w, _) = World(30f);
			var s = Tether(w);
			s.UltCharge = 1f;
			Tick(ref s, w, Buttons.Ultimate, pitch: 0.05f);
			Tick(ref s, w, pitch: 0.05f);
			Assert.True(s.UltAiming, "le canon est en main");
			Assert.Equal(1f, s.UltCharge);                                       // rien n'est dépensé tant qu'on n'a pas tiré
			Assert.True(LegendSim.ZiplinePlan(w, s, LegendSim.ViewDir(PlayerInput.Create(0, 0, 0, Buttons.None, 0, 0f, 0.05f, 0)), out _, out var end));
			Assert.InRange(end.Z, -30.5f, -29f);                                 // l'aperçu montre l'accroche sur le mur
			// un tir vers le ciel : rien à accrocher, on garde le canon
			Tick(ref s, w, Buttons.Fire, pitch: 1.3f); Tick(ref s, w, pitch: 1.3f);
			Assert.True(s.UltAiming); Assert.Equal(1f, s.UltCharge);
			// on prend une arme : annulé
			Tick(ref s, w, Buttons.None, pitch: 0.05f, slot: 1);
			Assert.False(s.UltAiming); Assert.Equal(1f, s.UltCharge);
			// de nouveau, et cette fois on tire sur le mur : posé
			Tick(ref s, w, Buttons.Ultimate, pitch: 0.05f); Tick(ref s, w, pitch: 0.05f);
			Assert.True(s.UltAiming);
			Tick(ref s, w, Buttons.Fire, pitch: 0.05f);
			Assert.False(s.UltAiming);
			Assert.True((s.Fired & (byte)AbilityFired.Ultimate) != 0, "le serveur pose le câble");
			Assert.Equal(0f, s.UltCharge, 2);
		}

		[Fact]
		public void The_Grapple_State_Survives_The_Network()
		{
			var s = new PlayerState { Legend = (byte)LegendId.Tether, TacCharges = 0, TacCd = 12f, GrapplePhase = GrapplePhase.Attached, GrappleAt = new Vec3(1, 2, 3), GrappleDir = new Vec3(0, 0, -1), GrappleLen = 7.5f, GrappleLeft = 3.25f };
			var wr = new BitWriter(256); s.Write(wr);
			var back = PlayerState.Read(new BitReader(wr.Buffer, 0, wr.ByteLength));
			Assert.Equal(GrapplePhase.Attached, back.GrapplePhase);
			Assert.Equal(7.5f, back.GrappleLen);
			Assert.Equal(3.25f, back.GrappleLeft);
			Assert.Equal(3f, back.GrappleAt.Z);
			Assert.Equal(-1f, back.GrappleDir.Z);
		}
	}
}
