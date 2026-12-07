using System;
using Godot;
using OpenEsport.Core;

namespace Openesport.Online
{
	/// <summary>
	/// Frappes aériennes (Halden : frappe d'obus ; Kestrel : feu roulant). Le serveur annonce chaque obus <see cref="Airstrike.FallSeconds"/>
	/// avant l'impact : un missile tombe du ciel jusqu'au point, puis l'impact (boule de feu, onde de choc, terre projetée, fumée, trace brûlée).
	/// </summary>
	public static partial class AirstrikeFx
	{
		private static readonly Random Rng = new();
		private static GradientTexture2D _scorch;

		/// <summary>Un missile part : il tombe de haut (un peu de biais) jusqu'à <paramref name="target"/> en <see cref="Airstrike.FallSeconds"/>.</summary>
		public static void Missile(Node parent, byte kind, Vector3 target)
		{
			if (parent == null || !GodotObject.IsInstanceValid(parent)) return;
			bool kestrel = kind == Airstrike.KestrelIncoming;
			// Halden : obus d'artillerie presque à la verticale ; Kestrel : roquettes plus inclinées
			float side = kestrel ? 28f : 9f, height = kestrel ? 55f : 85f;
			double a = Rng.NextDouble() * Math.PI * 2;
			var start = target + new Vector3((float)Math.Cos(a) * side, height, (float)Math.Sin(a) * side);
			var m = new MissileNode { From = start, To = target, Duration = Airstrike.FallSeconds, Kestrel = kestrel };
			parent.AddChild(m);
		}

		/// <summary>Impact d'un obus en <paramref name="at"/>. <paramref name="sound"/> faux : le son est déjà joué.</summary>
		public static void Impact(Node parent, byte kind, Vector3 at, bool sound)
		{
			if (parent == null || !GodotObject.IsInstanceValid(parent)) return;
			bool kestrel = kind == Airstrike.KestrelImpact;
			float k = kestrel ? 0.8f : 1f;
			GrenadeFx.FlashLight(parent, at + Vector3.Up * 1.2f, new Color(1f, 0.62f, 0.25f), 22f * k, 30f * k, 0.55f);
			// boule de feu, puis colonne de fumée sombre qui monte
			GrenadeFx.Burst(parent, GrenadeFx.Particles(40, 0.7f, 5f * k, 15f * k, 2.6f * k, 5.5f * k, new Vector3(0, 2f, 0), GrenadeFx.FireRamp(), true, true), at + Vector3.Up * 0.6f);
			var smoke = GrenadeFx.Particles(34, 4.5f, 1.5f, 5f, 4f * k, 9f * k, new Vector3(0, 1.4f, 0), DarkSmoke(), false, true);
			smoke.Direction = Vector3.Up; smoke.Spread = 40f;
			GrenadeFx.Burst(parent, smoke, at + Vector3.Up * 0.8f);
			// terre et cailloux projetés
			var dirt = GrenadeFx.Particles(46, 1.5f, 9f * k, 21f * k, 0.18f, 0.45f, new Vector3(0, -16f, 0), DirtRamp(), false, true);
			dirt.Direction = Vector3.Up; dirt.Spread = 38f;
			GrenadeFx.Burst(parent, dirt, at + Vector3.Up * 0.2f);
			// poussière qui roule au ras du sol
			var dust = GrenadeFx.Particles(26, 2.4f, 5f, 10f, 2.5f * k, 5f * k, new Vector3(0, 0.3f, 0), DustRamp(), false, true);
			dust.Direction = Vector3.Right; dust.Spread = 180f; dust.Flatness = 0.9f;
			GrenadeFx.Burst(parent, dust, at + Vector3.Up * 0.4f);
			GrenadeFx.Burst(parent, GrenadeFx.Particles(32, 1.1f, 8f, 20f, 0.06f, 0.16f, new Vector3(0, -9.8f, 0), GrenadeFx.EmberRamp(), true, true), at + Vector3.Up * 0.5f);
			Shockwave(parent, at, 9f * k);
			Scorch(parent, at, 2.6f * k);
			if (sound) GameAudio.Boom(parent, at, 1f);
		}

		/// <summary>Anneau d'air chaud qui s'élargit au ras du sol et s'efface.</summary>
		private static void Shockwave(Node parent, Vector3 at, float radius)
		{
			var mat = new StandardMaterial3D
			{
				AlbedoColor = new Color(1f, 0.8f, 0.55f, 0.55f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			var ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.85f, OuterRadius = 1f, Rings = 48, RingSegments = 6 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			parent.AddChild(ring);
			ring.GlobalPosition = at + Vector3.Up * 0.35f;
			ring.Scale = new Vector3(0.4f, 0.6f, 0.4f);
			var tw = ring.CreateTween().SetParallel();
			tw.TweenProperty(ring, "scale", new Vector3(radius, 1.4f, radius), 0.38f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
			tw.TweenProperty(mat, "albedo_color:a", 0f, 0.38f);
			tw.Chain().TweenCallback(Callable.From(ring.QueueFree));
		}

		/// <summary>Trace brûlée projetée sur le sol (suit le relief), qui s'efface en 14 s.</summary>
		private static void Scorch(Node parent, Vector3 at, float radius)
		{
			_scorch ??= new GradientTexture2D
			{
				Gradient = new Gradient { Offsets = new[] { 0f, 0.45f, 1f }, Colors = new[] { new Color(0.03f, 0.025f, 0.02f, 0.85f), new Color(0.06f, 0.05f, 0.04f, 0.6f), new Color(0.1f, 0.08f, 0.06f, 0f) } },
				Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f), Width = 128, Height = 128,
			};
			float r = radius * (0.85f + (float)Rng.NextDouble() * 0.3f);
			var decal = new Decal { TextureAlbedo = _scorch, Size = new Vector3(r * 2f, 4f, r * 2f), CullMask = 1, UpperFade = 0.3f, LowerFade = 0.3f };
			parent.AddChild(decal);
			decal.GlobalPosition = at;
			decal.RotateY((float)(Rng.NextDouble() * Math.PI * 2));
			var tw = decal.CreateTween();
			tw.TweenInterval(8f);
			tw.TweenProperty(decal, "modulate:a", 0f, 6f);
			tw.TweenCallback(Callable.From(decal.QueueFree));
		}

		private static Gradient DarkSmoke() => new Gradient { Offsets = new[] { 0f, 0.15f, 1f }, Colors = new[] { new Color(0.12f, 0.1f, 0.09f, 0f), new Color(0.16f, 0.14f, 0.12f, 0.7f), new Color(0.3f, 0.29f, 0.28f, 0f) } };
		private static Gradient DirtRamp() => new Gradient { Offsets = new[] { 0f, 0.7f, 1f }, Colors = new[] { new Color(0.3f, 0.22f, 0.14f, 1f), new Color(0.26f, 0.2f, 0.13f, 0.9f), new Color(0.26f, 0.2f, 0.13f, 0f) } };
		private static Gradient DustRamp() => new Gradient { Offsets = new[] { 0f, 0.2f, 1f }, Colors = new[] { new Color(0.55f, 0.47f, 0.37f, 0f), new Color(0.55f, 0.47f, 0.37f, 0.45f), new Color(0.6f, 0.53f, 0.44f, 0f) } };

		/// <summary>Le missile qui tombe : corps métallique, ailettes, propulseur allumé et traînée de fumée qui reste dans l'air.</summary>
		private partial class MissileNode : Node3D
		{
			public Vector3 From, To;
			public float Duration;
			public bool Kestrel;
			private float _t;
			private CpuParticles3D _trail, _fire;

			public override void _Ready()
			{
				TopLevel = true;
				var metal = new StandardMaterial3D { AlbedoColor = Kestrel ? new Color(0.22f, 0.25f, 0.28f) : new Color(0.28f, 0.3f, 0.24f), Metallic = 0.6f, Roughness = 0.45f };
				// le corps est le long de -Z (direction de vol après LookAt)
				var body = new Node3D();
				AddChild(body);
				body.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.16f, Height = 1.5f }, MaterialOverride = metal, RotationDegrees = new Vector3(-90, 0, 0) });
				body.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.16f, Height = 0.45f }, MaterialOverride = metal, RotationDegrees = new Vector3(-90, 0, 0), Position = new Vector3(0, 0, -0.97f) });
				for (int i = 0; i < 4; i++)
				{
					var fin = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.02f, 0.32f, 0.35f) }, MaterialOverride = metal, Position = new Vector3(0, 0, 0.6f) };
					fin.RotateZ(i * Mathf.Pi / 2f);
					fin.TranslateObjectLocal(new Vector3(0, 0.2f, 0));
					body.AddChild(fin);
				}
				var flame = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.75f, 0.35f), EmissionEnabled = true, Emission = new Color(1f, 0.55f, 0.15f), EmissionEnergyMultiplier = 6f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
				body.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.17f, Height = 0.5f }, MaterialOverride = flame, Position = new Vector3(0, 0, 0.82f) });
				body.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.6f, 0.25f), LightEnergy = 4f, OmniRange = 9f, Position = new Vector3(0, 0, 1f) });

				// traînée : dans le monde (pas attachée au missile), elle reste derrière lui et se dissipe
				_trail = GrenadeFx.Particles(70, 1.6f, 0.2f, 0.8f, 0.5f, 1.3f, new Vector3(0, 0.6f, 0), new Gradient { Offsets = new[] { 0f, 0.1f, 1f }, Colors = new[] { new Color(0.85f, 0.82f, 0.78f, 0f), new Color(0.8f, 0.78f, 0.74f, 0.6f), new Color(0.7f, 0.7f, 0.7f, 0f) } }, false, false);
				_trail.LocalCoords = false;
				_fire = GrenadeFx.Particles(30, 0.18f, 0.5f, 2f, 0.35f, 0.7f, Vector3.Zero, GrenadeFx.FireRamp(), true, false);
				_fire.LocalCoords = false;
				GetParent().AddChild(_trail);
				GetParent().AddChild(_fire);
				Place(0f);
			}

			private void Place(float t)
			{
				var pos = From.Lerp(To, t);
				GlobalPosition = pos;
				var dir = (To - From).Normalized();
				LookAt(pos + dir, Mathf.Abs(dir.Y) > 0.98f ? Vector3.Forward : Vector3.Up);
				var tail = pos - dir * 0.9f;
				if (GodotObject.IsInstanceValid(_trail)) _trail.GlobalPosition = tail;
				if (GodotObject.IsInstanceValid(_fire)) _fire.GlobalPosition = tail;
			}

			public override void _Process(double delta)
			{
				_t += (float)delta;
				float t = Mathf.Min(1f, _t / Mathf.Max(0.05f, Duration));
				Place(t * t * 0.35f + t * 0.65f);      // il accélère un peu en tombant
				if (t < 1f) return;
				// arrivé : la traînée cesse d'émettre et se dissipe ; l'impact est envoyé par le serveur
				foreach (var p in new[] { _trail, _fire })
				{
					if (!GodotObject.IsInstanceValid(p)) continue;
					p.Emitting = false;
					var e = p;
					p.GetTree().CreateTimer(e.Lifetime + 0.3).Timeout += () => { if (GodotObject.IsInstanceValid(e)) e.QueueFree(); };
				}
				QueueFree();
			}
		}
	}
}
