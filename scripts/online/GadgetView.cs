using System;
using System.Collections.Generic;
using Godot;
using OpenEsport.Core;

namespace Openesport.Online
{
	/// <summary>
	/// Dessine les objets posés par les capacités des légendes, d'après la liste que le serveur envoie dix fois par seconde (<see cref="GameClient.Gadgets"/>) :
	/// failles, dômes, fumées, zones de frappe et de feu roulant, tyroliennes, drones de soin, murs de réanimation, capsules, câbles de grappin.
	/// </summary>
	public partial class GadgetView : Node3D
	{
		private sealed class Entry
		{
			public GadgetInfo Info;
			public Node3D Node;
			public float Seen;
			/// <summary>Temps depuis la dernière liste du serveur (le crochet en vol est extrapolé entre deux listes).</summary>
			public float Since;
			/// <summary>Son : boucle de l'objet (dôme, fumée, faille, drone…).</summary>
			public Node Loop;
		}

		private readonly Dictionary<ushort, Entry> _items = new();
		/// <summary>Position d'un joueur (pour le câble du grappin d'un autre), ou null s'il n'est pas affiché.</summary>
		public Func<ushort, Vector3?> PlayerHand;
		/// <summary>Mon identifiant : mon propre grappin est dessiné d'après ma prédiction, pas d'après le serveur.</summary>
		public ushort Me = 0xFFFF;
		/// <summary>Mon équipe : les zones adverses sont rouges, les nôtres orange.</summary>
		public byte MyTeam;

		private static Vector3 V(Vec3 v) => new Vector3(v.X, v.Y, v.Z);

		public void Apply(List<GadgetInfo> list)
		{
			var seen = new HashSet<ushort>();
			foreach (var g in list)
			{
				if (g.Kind == GadgetKind.Grapple && g.Owner == Me) continue;
				seen.Add(g.Id);
				if (!_items.TryGetValue(g.Id, out var e) || e.Info.Kind != g.Kind)
				{
					if (e != null && GodotObject.IsInstanceValid(e.Node)) e.Node.QueueFree();
					e = new Entry { Info = g, Node = Build(g) };
					AddChild(e.Node);
					if (g.Kind == GadgetKind.Dome) SnapToGround(e.Node);
					_items[g.Id] = e;
					GadgetAppeared(e);
				}
				else GadgetChanged(e, g);
				e.Info = g;
				e.Since = 0f;
				Update(e);
			}
			var gone = new List<ushort>();
			foreach (var kv in _items) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
			foreach (var id in gone) { GadgetGone(_items[id]); if (GodotObject.IsInstanceValid(_items[id].Node)) _items[id].Node.QueueFree(); _items.Remove(id); }
		}

		public override void _Process(double delta)
		{
			foreach (var e in _items.Values)
			{
				e.Seen += (float)delta;
				e.Since += (float)delta;
				if (e.Info.Kind == GadgetKind.Grapple && e.Node is GrappleLine line && PlayerHand != null)
				{
					var hand = PlayerHand(e.Info.Owner);
					var phase = (GrapplePhase)e.Info.Aux;
					if (!hand.HasValue) { line.Visible = false; continue; }
					var hook = V(e.Info.Pos);
					float t = Mathf.Min(e.Since, 0.15f);
					if (phase == GrapplePhase.Flying) hook += V(e.Info.Pos2) * (Legends.F("legend.tether.grappleHookSpeed") * t);
					else if (phase == GrapplePhase.Retracting) hook = hook.Lerp(hand.Value, Mathf.Min(1f, t / 0.25f));
					line.Set(hand.Value, hook, V(e.Info.Pos2), phase, (float)delta);
				}
				else if (e.Info.Kind == GadgetKind.SupplyPod) UpdatePod(e);
			}
		}

		// ------------------------------------------------------------------ sons (SoundBank : rien tant que les fichiers ne sont pas dans le jeu)


		/// <summary>Un objet apparaît : son de pose, puis sa boucle tant qu'il est là.</summary>
		private void GadgetAppeared(Entry e)
		{
			var pos = V(e.Info.Pos);
			var (once, loop) = e.Info.Kind switch
			{
				GadgetKind.Dome => ("halden_dome_forme", "halden_dome_boucle"),
				GadgetKind.Smoke => ("kestrel_fumi_libere", "kestrel_fumi_boucle"),
				GadgetKind.Strike => ("halden_frappe_alerte", null),
				GadgetKind.Barrage => ("kestrel_barrage_alerte", null),
				GadgetKind.Zipline => ("tether_tyro_plante", null),
				GadgetKind.HealDrone => (e.Info.Owner == Me ? null : "solace_drone_lance", "solace_drone_vol"),
				GadgetKind.ReviveWall => ("solace_mur_deploie", null),
				GadgetKind.SupplyPod => ("solace_capsule_descente", null),
				GadgetKind.Rift => ("vesper_faille_ouverte", "vesper_faille_boucle"),
				GadgetKind.RiftAnchor => (e.Info.Owner == Me ? null : "vesper_faille_debut", null),
				GadgetKind.Grapple => ("tether_grappin_part", null),
				_ => ((string)null, (string)null),
			};
			if (e.Info.Kind == GadgetKind.Dome) SoundBank.Play(this, "halden_dome_sol", pos);          // la grenade du dôme touche le sol
			if (e.Info.Kind == GadgetKind.Smoke) SoundBank.Play(this, "kestrel_fumi_impact", pos);     // la grenade fumigène touche le sol
			if (once != null) SoundBank.Play(this, once, pos);
			if (loop != null) e.Loop = SoundBank.StartLoop(e.Node, loop, pos, -4f);
		}

		/// <summary>Y a-t-il en ce moment un objet de cette sorte (faille…) ?</summary>
		public bool Any(GadgetKind kind)
		{
			foreach (var e in _items.Values) if (e.Info.Kind == kind) return true;
			return false;
		}

		/// <summary>Un objet change : obus qui commencent à tomber, capsule qui se pose, dôme qui faiblit.</summary>
		private void GadgetChanged(Entry e, GadgetInfo g)
		{
			var pos = V(g.Pos);
			if (g.Kind == GadgetKind.SupplyPod && e.Info.Value < 255 && g.Value == 255) SoundBank.Play(this, "solace_capsule_atterrit", pos);
			if (g.Kind == GadgetKind.Rift && g.Value < e.Info.Value) SoundBank.Play(this, "vesper_faille_touche", pos, -2f);
			if (g.Kind == GadgetKind.HealDrone && g.Value < e.Info.Value) SoundBank.Play(this, "solace_drone_touche", pos, -2f);
			if (g.Kind == GadgetKind.Strike && e.Info.Value == 0 && g.Value > 0) SoundBank.Play(this, "halden_frappe_sifflement", pos);       // les obus arrivent
			if (g.Kind == GadgetKind.Barrage && e.Info.Value == 0 && g.Value > 0) SoundBank.Play(this, "kestrel_barrage_sifflement", pos);
			if (g.Kind == GadgetKind.Dome && e.Info.Value >= 64 && g.Value < 64)
			{
				SoundBank.Stop(ref e.Loop);
				e.Loop = SoundBank.StartLoop(e.Node, "halden_dome_faible", pos, -4f);
			}
		}

		/// <summary>Un objet disparaît : détruit ou arrivé à sa fin.</summary>
		private void GadgetGone(Entry e)
		{
			var pos = V(e.Info.Pos);
			bool broken = e.Info.Value > 12;      // il restait de la vie : détruit avant sa fin
			string id = e.Info.Kind switch
			{
				GadgetKind.Dome => broken ? "halden_dome_detruit" : "halden_dome_fin",
				GadgetKind.Smoke => "kestrel_fumi_dissipe",
				GadgetKind.Strike => "halden_frappe_fin",
				GadgetKind.Barrage => "kestrel_barrage_fin",
				GadgetKind.HealDrone => broken ? "solace_drone_detruit" : "solace_drone_fin",
				GadgetKind.ReviveWall => broken ? "solace_mur_casse" : null,
				GadgetKind.SupplyPod => "solace_capsule_ouvre",
				GadgetKind.Rift => "vesper_faille_ferme",
				_ => null,
			};
			if (id != null) SoundBank.Play(this, id, pos);
		}

		// ------------------------------------------------------------------ construction

		private Node3D Build(GadgetInfo g)
		{
			var pos = V(g.Pos);
			switch (g.Kind)
			{
				case GadgetKind.Rift:
				{
					var root = new Node3D { Name = "Faille" };
					root.AddChild(Portal(V(g.Pos), V(g.Pos2) - V(g.Pos), g.Radius, 1f));
					root.AddChild(Portal(V(g.Pos2), V(g.Pos) - V(g.Pos2), g.Radius, 1f));
					return root;
				}
				case GadgetKind.RiftAnchor: { var root = new Node3D { Name = "DepartFaille" }; root.AddChild(Portal(pos, Vector3.Forward, 0.8f, 0.6f)); return root; }
				case GadgetKind.Dome: return Dome(pos, g.Radius);
				case GadgetKind.Smoke: return Smoke(pos, g.Radius);
				case GadgetKind.Strike: return Zone(pos, g.Radius, g.Team);
				case GadgetKind.Barrage: return Band(pos, V(g.Pos2), g.Radius, g.Team);
				case GadgetKind.Zipline: return Cable(V(g.Pos), V(g.Pos2));
				case GadgetKind.HealDrone: return Drone(pos, g.Radius);
				case GadgetKind.ReviveWall: return Wall(pos, V(g.Pos2));
				case GadgetKind.SupplyPod: return Pod(pos);
				case GadgetKind.Grapple: return new GrappleLine { Name = "Grappin" };
			}
			return new Node3D();
		}

		private void Update(Entry e)
		{
			float life = e.Info.Value / 255f;
			switch (e.Info.Kind)
			{
				case GadgetKind.Smoke:
					// la fumée s'éclaircit à la fin
					foreach (var c in e.Node.GetChildren()) if (c is CpuParticles3D p) p.Emitting = life > 0.08f;
					break;
				case GadgetKind.Strike:
				case GadgetKind.Barrage:
					// les obus tombent : la zone s'allume
					if (e.Node.GetNodeOrNull<Decal>("Sol") is { } sol)
						sol.Modulate = sol.Modulate with { A = e.Info.Value > 0 ? 1f : 0.6f };
					break;
				case GadgetKind.HealDrone:
					if (e.Node is Hover hover) hover.Base = V(e.Info.Pos);
					break;
				case GadgetKind.ReviveWall:
					if (e.Node.GetNodeOrNull<MeshInstance3D>("Paroi") is { MaterialOverride: StandardMaterial3D w })
						w.AlbedoColor = w.AlbedoColor with { A = 0.18f + 0.3f * life };
					break;
			}
		}

		private static StandardMaterial3D Glow(Color c, float energy = 2f, float alpha = 1f) => new StandardMaterial3D
		{
			AlbedoColor = c with { A = alpha }, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = energy,
			Transparency = alpha < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};

		/// <summary>Un bout de faille : anneau violet dressé, tourné vers l'autre bout, avec un voile qui tourbillonne.</summary>
		private static Node3D Portal(Vector3 at, Vector3 toward, float radius, float scale)
		{
			var root = new Node3D { Position = at + Vector3.Up * 1.05f };
			var flat = new Vector3(toward.X, 0, toward.Z);
			if (flat.LengthSquared() > 0.01f) root.LookAtFromPosition(root.Position, root.Position + flat, Vector3.Up);
			var color = new Color(0.62f, 0.38f, 1f);
			var ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.86f * scale, OuterRadius = 1.0f * scale, Rings = 24, RingSegments = 8 }, MaterialOverride = Glow(color, 3f), RotationDegrees = new Vector3(90, 0, 0) };
			root.AddChild(ring);
			var veil = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.86f * scale, BottomRadius = 0.86f * scale, Height = 0.02f, RadialSegments = 24 }, MaterialOverride = Glow(new Color(0.25f, 0.1f, 0.5f), 1.5f, 0.55f), RotationDegrees = new Vector3(90, 0, 0) };
			root.AddChild(veil);
			var sparks = GrenadeFx.Particles(30, 1.2f, 0.2f, 0.8f, 0.05f, 0.12f, Vector3.Zero, new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { color, color with { A = 0f } } }, true, false);
			sparks.EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring; sparks.EmissionRingRadius = 0.95f * scale; sparks.EmissionRingInnerRadius = 0.8f * scale; sparks.EmissionRingHeight = 0.05f;
			sparks.EmissionRingAxis = Vector3.Forward;
			sparks.OneShot = false; sparks.Explosiveness = 0f;
			root.AddChild(sparks);
			root.AddChild(new OmniLight3D { LightColor = color, OmniRange = 4f, LightEnergy = 1.5f, ShadowEnabled = false });
			return root;
		}

		// Contact avec le décor adouci (profondeur de la scène) et liseré lumineux là où la bulle touche le sol ou un mur :
		// le relief qui coupe la bulle ne la découpe plus en éclats.
		private const string DomeShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_add;
uniform vec4 tint : source_color = vec4(0.3, 0.65, 1.0, 1.0);
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
void fragment() {
	float scene = texture(depth_tex, SCREEN_UV).r;
	vec4 world = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene, 1.0);
	float gap = -world.z / world.w - (-VERTEX.z);          // distance entre la bulle et le décor derrière elle
	float contact = 1.0 - smoothstep(0.0, 0.35, gap);
	float soft = smoothstep(0.0, 0.6, gap);
	float rim = pow(1.0 - abs(dot(NORMAL, VIEW)), 2.5);
	float hex = 0.5 + 0.5 * sin(UV.x * 160.0) * sin(UV.y * 90.0);
	ALBEDO = tint.rgb;
	ALPHA = clamp((0.04 + rim * 0.55 + hex * 0.03) * soft + contact * 0.45, 0.0, 1.0);
}";
		private static Shader _domeShader;

		/// <summary>
		/// Pose le dôme sur le sol affiché : le serveur donne la hauteur de sa grille, qui peut être sous le relief visible (dôme enterré)
		/// ou au-dessus. Un rayon vers le bas, autour du point reçu, donne le vrai sol.
		/// </summary>
		private void SnapToGround(Node3D node)
		{
			var space = GetWorld3D()?.DirectSpaceState;
			if (space == null) return;
			var at = node.GlobalPosition;
			var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 1.5f, at + Vector3.Down * 3f));
			if (hit.Count > 0) node.GlobalPosition = hit["position"].AsVector3();
		}

		/// <summary>Dôme : demi-sphère bleutée, plus visible sur les bords.</summary>
		private static Node3D Dome(Vector3 at, float radius)
		{
			var root = new Node3D { Name = "Dome", Position = at };
			_domeShader ??= new Shader { Code = DomeShader };
			var mesh = new SphereMesh { Radius = radius, Height = radius * 2f, IsHemisphere = true, RadialSegments = 48, Rings = 18 };
			root.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = new ShaderMaterial { Shader = _domeShader }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.16f, Height = 0.35f }, MaterialOverride = Glow(new Color(0.3f, 0.65f, 1f), 2f), Position = Vector3.Up * 0.17f });
			return root;
		}

		/// <summary>Fumée : un gros nuage gris, dense, qui bouche la vue.</summary>
		private static Node3D Smoke(Vector3 at, float radius)
		{
			var root = new Node3D { Name = "Fumee", Position = at + Vector3.Up * (radius * 0.45f) };
			var ramp = new Gradient { Offsets = new[] { 0f, 0.15f, 0.85f, 1f }, Colors = new[] { new Color(0.55f, 0.55f, 0.56f, 0f), new Color(0.55f, 0.55f, 0.56f, 0.92f), new Color(0.5f, 0.5f, 0.52f, 0.92f), new Color(0.5f, 0.5f, 0.52f, 0f) } };
			var p = GrenadeFx.Particles(70, 5f, 0.05f, 0.4f, radius * 0.7f, radius * 1.05f, new Vector3(0, 0.05f, 0), ramp, false, false);
			p.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere; p.EmissionSphereRadius = radius * 0.75f;
			p.OneShot = false; p.Explosiveness = 0f; p.Preprocess = 4f;
			root.AddChild(p);
			return root;
		}

		/// <summary>Zone bombardée : disque rouge projeté au sol (suit le relief ; orange si elle est à notre équipe) et colonne de fumée sur la balise.</summary>
		private Node3D Zone(Vector3 at, float radius, byte team)
		{
			var col = team == MyTeam ? new Color(1f, 0.55f, 0.15f) : new Color(1f, 0.15f, 0.12f);
			var root = new Node3D { Name = "Frappe", Position = at };
			_discTex ??= MarkTexture(true);
			root.AddChild(GroundMark(_discTex, new Vector3(radius * 2f, Mathf.Max(10f, radius * 1.5f), radius * 2f), col));
			root.AddChild(Beacon(col));
			return root;
		}

		private Node3D Band(Vector3 from, Vector3 to, float half, byte team)
		{
			var col = team == MyTeam ? new Color(1f, 0.55f, 0.15f) : new Color(1f, 0.15f, 0.12f);
			var root = new Node3D { Name = "FeuRoulant", Position = from };
			var d = to - from; d.Y = 0;
			float len = Mathf.Max(d.Length(), 0.5f);
			_bandTex ??= MarkTexture(false);
			var sol = GroundMark(_bandTex, new Vector3(half * 2f, Mathf.Max(10f, len * 0.5f), len), col);
			sol.Position = d * 0.5f + Vector3.Up * ((to.Y - from.Y) * 0.5f);
			if (d.Length() > 0.1f) sol.Rotation = new Vector3(0f, Mathf.Atan2(d.X, d.Z), 0f);
			root.AddChild(sol);
			root.AddChild(Beacon(col));
			return root;
		}

		private static ImageTexture _discTex, _bandTex;

		/// <summary>Marque projetée sur le sol (décalque) : épouse le relief au lieu de flotter.</summary>
		private static Decal GroundMark(Texture2D tex, Vector3 size, Color col) => new Decal
		{
			Name = "Sol", TextureAlbedo = tex, TextureEmission = tex, EmissionEnergy = 1.5f, Size = size,
			Modulate = col with { A = 0.6f }, CullMask = 1, UpperFade = 0.15f, LowerFade = 0.15f,
		};

		/// <summary>Texture blanche : intérieur translucide et bord plein (disque ou rectangle).</summary>
		private static ImageTexture MarkTexture(bool disc)
		{
			const int n = 128;
			var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
			for (int y = 0; y < n; y++)
				for (int x = 0; x < n; x++)
				{
					float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
					float r = disc ? Mathf.Sqrt(u * u + v * v) : Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
					float a = r > 1f ? 0f : r > 0.94f ? 1f : 0.35f;
					img.SetPixel(x, y, new Color(1f, 1f, 1f, a));
				}
			return ImageTexture.CreateFromImage(img);
		}

		/// <summary>Balise : un petit cylindre qui clignote et une colonne de fumée colorée.</summary>
		private static Node3D Beacon(Color col)
		{
			var b = new Node3D();
			b.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.12f, Height = 0.4f }, MaterialOverride = Glow(col, 3f), Position = Vector3.Up * 0.2f });
			var smoke = GrenadeFx.Particles(30, 3.5f, 0.6f, 1.4f, 0.4f, 1.2f, new Vector3(0, 2.2f, 0), new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { col with { A = 0.7f }, col with { A = 0f } } }, false, false);
			smoke.OneShot = false; smoke.Explosiveness = 0f; smoke.Direction = Vector3.Up; smoke.Spread = 8f;
			b.AddChild(smoke);
			return b;
		}

		/// <summary>Tyrolienne posée : câble tendu entre deux ancres.</summary>
		private static Node3D Cable(Vector3 a, Vector3 b)
		{
			var root = new Node3D { Name = "Tyrolienne" };
			var rope = new Rope { Thickness = 0.035f, Color = new Color(0.95f, 0.78f, 0.1f) };
			root.AddChild(rope);
			rope.Set(a, b);
			foreach (var p in new[] { a, b })
				root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.25f, 0.25f, 0.25f) }, MaterialOverride = Glow(new Color(0.95f, 0.78f, 0.1f), 1.5f), Position = p });
			return root;
		}

		/// <summary>Drone de soin : petite sphère qui flotte, anneau vert et halo de la zone de soin.</summary>
		private static Node3D Drone(Vector3 at, float radius)
		{
			var root = new Hover { Name = "Drone", Position = at };
			var green = new Color(0.25f, 0.9f, 0.6f);
			root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.95f, 0.95f), Metallic = 0.4f, Roughness = 0.3f } });
			root.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.28f }, MaterialOverride = Glow(green, 2.5f) });
			var halo = new MeshInstance3D { Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 32, Rings = 12 }, MaterialOverride = Glow(green, 0.6f, 0.05f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = Vector3.Down * 1.0f };
			root.AddChild(halo);
			var sparkle = GrenadeFx.Particles(16, 1.2f, 0.3f, 0.8f, 0.05f, 0.1f, new Vector3(0, -0.6f, 0), new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { green, green with { A = 0f } } }, true, false);
			sparkle.OneShot = false; sparkle.Explosiveness = 0f; sparkle.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere; sparkle.EmissionSphereRadius = radius * 0.6f; sparkle.Position = Vector3.Down;
			root.AddChild(sparkle);
			root.AddChild(new OmniLight3D { LightColor = green, OmniRange = 3f, LightEnergy = 1f, ShadowEnabled = false });
			return root;
		}

		/// <summary>Mur de réanimation : panneau bleu translucide dressé devant le coéquipier relevé.</summary>
		private static Node3D Wall(Vector3 foot, Vector3 facing)
		{
			var root = new Node3D { Name = "Mur", Position = foot };
			var f = new Vector3(facing.X, 0, facing.Z);
			if (f.LengthSquared() > 0.01f) root.LookAtFromPosition(foot, foot + f, Vector3.Up);
			var color = new Color(0.35f, 0.75f, 1f);
			root.AddChild(new MeshInstance3D { Name = "Paroi", Mesh = new BoxMesh { Size = new Vector3(GadgetShapes.WallHalfWidth * 2f, GadgetShapes.WallHeight, 0.05f) }, MaterialOverride = Glow(color, 1.5f, 0.45f), Position = Vector3.Up * (GadgetShapes.WallHeight * 0.5f) });
			root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(GadgetShapes.WallHalfWidth * 2f, 0.06f, 0.08f) }, MaterialOverride = Glow(color, 3f), Position = Vector3.Up * GadgetShapes.WallHeight });
			return root;
		}

		/// <summary>Capsule de ravitaillement : cercle vert au sol, capsule qui descend du ciel.</summary>
		private static Node3D Pod(Vector3 at)
		{
			var root = new Node3D { Name = "Capsule", Position = at };
			var green = new Color(0.24f, 0.86f, 0.69f);
			root.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 1.3f, OuterRadius = 1.5f, Rings = 40 }, MaterialOverride = Glow(green, 2.5f), Position = Vector3.Up * 0.1f });
			var pod = new Node3D { Name = "Corps" };
			pod.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.6f, Height = 2f }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.93f, 0.92f), Metallic = 0.5f, Roughness = 0.35f }, Position = Vector3.Up });
			pod.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.62f, BottomRadius = 0.62f, Height = 0.15f }, MaterialOverride = Glow(green, 2f), Position = Vector3.Up * 1.1f });
			var trail = GrenadeFx.Particles(30, 1.4f, 0.5f, 1.5f, 0.4f, 1.0f, new Vector3(0, 3f, 0), GrenadeFx.FireRamp(), true, false);
			trail.OneShot = false; trail.Explosiveness = 0f; trail.Position = Vector3.Up * 2.2f;
			pod.AddChild(trail);
			root.AddChild(pod);
			return root;
		}

		private static void UpdatePod(Entry e)
		{
			var body = e.Node.GetNodeOrNull<Node3D>("Corps");
			if (body == null) return;
			float t = e.Info.Value / 255f;
			body.Position = Vector3.Up * Mathf.Lerp(90f, 0f, Mathf.Clamp(t, 0f, 1f));
		}

		/// <summary>Câble (grappin, tyrolienne) : un cylindre étiré entre deux points.</summary>
		public partial class Rope : MeshInstance3D
		{
			public float Thickness = 0.025f;
			public Color Color = new Color(0.85f, 0.85f, 0.8f);

			public override void _Ready()
			{
				Mesh = new CylinderMesh { TopRadius = Thickness, BottomRadius = Thickness, Height = 1f, RadialSegments = 6, Rings = 1 };
				MaterialOverride = new StandardMaterial3D { AlbedoColor = Color, Metallic = 0.6f, Roughness = 0.4f };
				CastShadow = ShadowCastingSetting.Off;
			}

			public void Set(Vector3 a, Vector3 b)
			{
				var d = b - a;
				float len = d.Length();
				if (len < 0.01f) { Visible = false; return; }
				Visible = true;
				var up = d / len;
				var side = Mathf.Abs(up.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
				var x = up.Cross(side).Normalized();
				var z = x.Cross(up).Normalized();
				GlobalTransform = new Transform3D(new Basis(x, up * len, z), (a + b) * 0.5f);
			}
		}

		/// <summary>Le drone flotte doucement et suit, en glissant, la position que le serveur lui donne.</summary>
		private partial class Hover : Node3D
		{
			private float _t;
			private bool _placed;
			/// <summary>Position donnée par le serveur (le drone suit un joueur).</summary>
			public Vector3 Base;
			public override void _Process(double delta)
			{
				if (!_placed) { _placed = true; if (Base == Vector3.Zero) Base = Position; _smooth = Base; }
				_t += (float)delta;
				_smooth = _smooth.Lerp(Base, 1f - Mathf.Exp(-8f * (float)delta));
				Position = _smooth + Vector3.Up * (Mathf.Sin(_t * 2.2f) * 0.12f);
				RotateY((float)delta * 1.5f);
			}
			private Vector3 _smooth;
		}
	}
}
