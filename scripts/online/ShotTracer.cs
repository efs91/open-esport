using System.Collections.Generic;
using Godot;
using OpenEsport.Core;

namespace Openesport.Online
{
	/// <summary>
	/// Balle visible en multijoueur, dans l'esprit d'Apex Legends : la balle suit la même trajectoire que sur le serveur
	/// (250 m/s, gravité) et laisse derrière elle une traînée de fumée qui reste un moment (~0,6 s) : elle s'élargit, devient
	/// irrégulière et s'estompe, pour qu'on voie la trajectoire. Un peu de couleur de la munition près de la balle.
	/// Elle s'arrête sur le monde reçu, les vitres intactes et les protections de légende (impacts locaux).
	/// Le serveur seul décide des dégâts : ceci n'est que l'affichage.
	/// </summary>
	public partial class ShotTracer : Node3D
	{
		/// <summary>Mêmes valeurs que le serveur (réglage reçu à la connexion).</summary>
		public static float Speed => OpenEsport.Core.GameBalance.BulletSpeed;
		public static float Gravity => OpenEsport.Core.GameBalance.BulletGravity;
		/// <summary>Durée de vie d'un point du ruban : la traînée reste visible ce temps-là.</summary>
		public const float TrailSeconds = 0.6f;
		private const float MaxFlightSeconds = 3f;
		private const float HeadWidth = 0.1f;
		private const float SmokeSpread = 1.0f;   // largeur ajoutée par la fumée à l'extrémité la plus ancienne

		private struct Point { public Vector3 Pos; public double Born; public float Dist; }

		private readonly List<Point> _points = new();
		private Vector3 _pos, _vel;
		private float _flight;
		private float _size = 1;
		private MeshInstance3D _bolt;
		private bool _stopped;
		private Color _color;
		private ImmediateMesh _mesh;
		private double _now;
		private float _seed;
		private ShotCollision _collision;
		private ShotImpacts _impacts;
		private Vector3 _muzzleOffset;
		private Vector3 _previousVisualPos;
		private RockImpactGeometry _rocks;
		private Vector3 _shotOrigin;

		private static Shader _sharedShader;

		/// <summary>Compile le shader de traînée avant le premier tir.</summary>
		public static void WarmUp(Node parent) => Spawn(parent, new Vector3(0, -500f, 0), Vector3.Down, Colors.White);

		private const string SmokeShader = @"
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
uniform float seed = 0.0;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
void fragment() {
	float across = abs(UV.x * 2.0 - 1.0);
	float soft = 1.0 - smoothstep(0.0, 1.0, across);
	soft *= soft;
	float n = vnoise(vec2(UV.y * 0.45 + seed, UV.x * 3.0)) * 0.6 + vnoise(vec2(UV.y * 1.3 + seed * 3.1, UV.x * 6.0)) * 0.4;
	ALBEDO = COLOR.rgb;
	ALPHA = clamp(COLOR.a * soft * (0.25 + 1.1 * n), 0.0, 1.0);
}
";

		/// <summary>Couleur de traînée selon le type de munition (1 = 9 mm, 2 = fusil, 3 = cartouches), comme les couleurs de munitions d'Apex.</summary>
		public static Color ColorFor(int ammoType) => ammoType switch
		{
			1 => new Color(1.0f, 0.62f, 0.15f),   // légères : orange
			2 => new Color(0.45f, 1.0f, 0.45f),   // lourdes : vert
			3 => new Color(1.0f, 0.28f, 0.22f),   // cartouches : rouge
			4 => new Color(0.55f, 0.8f, 1.0f),    // précision : bleu clair
			_ => new Color(1.0f, 0.9f, 0.5f),
		};

		/// <param name="speed">Vitesse de la balle (m/s) ; 0 = vitesse commune. Chaque arme peut avoir la sienne (sniper).</param>
		public static void Spawn(Node parent, Vector3 from, Vector3 direction, Color color, float speed = 0f, ShotAppearance appearance = ShotAppearance.Standard,
			ShotCollision collision = null, ShotImpacts impacts = null, Vector3? trajectoryOrigin = null, RockImpactGeometry rocks = null)
		{
			if (!GodotObject.IsInstanceValid(parent)) return;
			var origin = trajectoryOrigin ?? from;
			var offset = from - origin;
			// Un canon qui dépasse une vitre/un mur ne doit pas faire naître une traînée de l'autre côté.
			if (collision != null && offset.LengthSquared() > .0001f && collision.Raycast(C(origin), C(offset.Normalized()), offset.Length(), out _)) offset = Vector3.Zero;
			var t = new ShotTracer { _pos = origin, _muzzleOffset = offset, _vel = direction.Normalized() * (speed > 0f ? speed : Speed), _color = color,
				_collision = collision, _impacts = impacts, _rocks = rocks, _shotOrigin = origin };
			if (appearance == ShotAppearance.WalkerMachineGun || appearance == ShotAppearance.WalkerCannon)
			{
				bool cannon = appearance == ShotAppearance.WalkerCannon;
				t._size = cannon ? 5f : 2.4f;
				t._color = cannon ? new Color("#ff9148") : new Color("#ffe598");
			}
			parent.AddChild(t);
		}

		public override void _Ready()
		{
			TopLevel = true;
			GlobalTransform = Transform3D.Identity;
			if (_size > 1)
			{
				float radius = HeadWidth * _size * .5f;
				_bolt = new MeshInstance3D {
					Position = _pos, Mesh = new SphereMesh { Radius = radius, Height = 2 * radius, RadialSegments = 8, Rings = 4 },
					MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = _color },
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
				};
				AddChild(_bolt);
			}
			_seed = GD.Randf() * 100f;
			_sharedShader ??= new Shader { Code = SmokeShader };   // un seul shader pour toutes les balles : il n'est compilé qu'une fois
			var _smoke = new ShaderMaterial { Shader = _sharedShader };
			_smoke.SetShaderParameter("seed", _seed);
			_mesh = new ImmediateMesh();
			AddChild(new MeshInstance3D
			{
				Mesh = _mesh,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				ExtraCullMargin = 1000f,
				MaterialOverride = _smoke,
			});
			_now = Time.GetTicksMsec() / 1000.0;
			_points.Add(new Point { Pos = _pos + _muzzleOffset, Born = _now, Dist = 0f });
			_previousVisualPos = _points[0].Pos;
		}

		public override void _PhysicsProcess(double delta)
		{
			if (_stopped) return;
			float dt = (float)delta;
			_flight += dt;
			_vel += Vector3.Down * Gravity * dt;
			Vector3 step = _vel * dt;
			if (step.LengthSquared() < .0000001f) return;
			ShotContact contact = default;
			bool stop;
			bool showImpact = true;
			if (_collision != null)
			{
				stop = _collision.Raycast(C(_pos), C(step.Normalized()), step.Length(), out contact);
				// Normal exacte du mesh quand il dispose d'une collision Godot à la même surface.
				if (stop && contact.Surface == ShotSurface.Wall)
				{
					bool rock = contact.SurfaceId >= 0 && _rocks != null && _rocks.Refine(ref contact, _pos, step.Normalized(), _shotOrigin, out showImpact);
					if (!rock)
					{
						showImpact = true;
						// La simulation voit les objets ronds (poteaux, tuyaux, cuves) comme des boîtes : l'impact se pose sur la surface visible,
						// jusqu'à 0,6 m derrière le coin de la boîte.
						var hit = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(_pos, V(contact.Position) + step.Normalized() * .6f));
						if (hit.Count > 0)
						{
							var at = hit["position"].AsVector3();
							if (at.DistanceTo(V(contact.Position)) < .6f)
							{
								contact.Normal = C(hit["normal"].AsVector3());
								contact.Position = C(at);
								contact.Distance = _pos.DistanceTo(at);
							}
						}
					}
				}
				ReliefRefine(step, ref stop, ref contact, ref showImpact);
			}
			else
			{
				var hit = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(_pos, _pos + step));
				stop = hit.Count > 0;
				if (stop) contact = new ShotContact { Position = C(hit["position"].AsVector3()), Normal = C(hit["normal"].AsVector3()) };
			}
			_pos = stop ? V(contact.Position) : _pos + step;
			var visiblePos = stop ? _pos : _pos + _muzzleOffset * Mathf.Max(0f, 1f - _flight / .06f);
			_previousVisualPos = _points.Count > 0 ? _points[^1].Pos : visiblePos;
			_points.Add(new Point { Pos = visiblePos, Born = Time.GetTicksMsec() / 1000.0, Dist = _points.Count > 0 ? _points[^1].Dist + _points[^1].Pos.DistanceTo(visiblePos) : 0f });
			if (!stop) Whiz(_pos - step, _pos);
			if (stop) { _stopped = true; if (showImpact) { if (GodotObject.IsInstanceValid(_impacts)) _impacts.Spawn(contact); else Spark(); } ImpactSound(contact); }
			else if (_flight >= MaxFlightSeconds) _stopped = true;
		}

		private bool _whizzed;

		/// <summary>Son de l'impact selon ce que la balle touche (terrain, roche ou mur, vitre, dôme, mur de réanimation).</summary>
		private void ImpactSound(ShotContact contact)
		{
			string id = contact.Surface switch
			{
				ShotSurface.Glass => "impact_vitre",
				ShotSurface.Shield => _collision?.GadgetKindOf(contact.SurfaceId) == OpenEsport.Core.GadgetKind.ReviveWall ? "solace_mur_balle" : "halden_dome_balle",
				_ => contact.SurfaceId < 0 ? "impact_terre" : "impact_pierre",
			};
			SoundBank.Play(GetParent(), id, V(contact.Position), -4f, 0.12f);
		}

		/// <summary>Balle d'un autre qui passe à moins de 3 m de la caméra : sifflement, une fois par balle.</summary>
		private void Whiz(Vector3 a, Vector3 b)
		{
			if (_whizzed) return;
			var cam = GetViewport()?.GetCamera3D();
			if (cam == null) return;
			var c = cam.GlobalPosition;
			if (_shotOrigin.DistanceTo(c) < 6f) { _whizzed = true; return; }     // ma balle (ou tirée tout près) : pas de sifflement
			var ab = b - a;
			float t = Mathf.Clamp((c - a).Dot(ab) / Mathf.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
			if ((a + ab * t).DistanceTo(c) > 3f) return;
			_whizzed = true;
			SoundBank.Play(GetParent(), "balle_siffle", a + ab * t, -2f, 0.1f);
		}

		/// <summary>
		/// Relief maillé (Frontière V3, groupe relief_surface) : la grille du serveur arrondit les falaises ; l'impact se pose sur la roche visible.
		/// Sol touché par la simulation : on prolonge le rayon jusqu'à 6 m pour trouver la vraie paroi ; roche visible avant tout le reste : la balle s'y arrête.
		/// </summary>
		private void ReliefRefine(Vector3 step, ref bool stop, ref ShotContact contact, ref bool showImpact)
		{
			if (!GetTree().HasGroup("relief_surface")) return;
			var dir = step.Normalized();
			float len = step.Length();
			bool terrain = stop && contact.Surface == ShotSurface.Wall && contact.SurfaceId < 0
				&& System.MathF.Abs(contact.Position.Y - _collision.World.HeightAt(contact.Position.X, contact.Position.Z)) < .35f;
			float reach = terrain ? contact.Distance + 6f : (stop ? contact.Distance : len);
			var hit = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(_pos, _pos + dir * reach));
			if (hit.Count == 0 || hit["collider"].AsGodotObject() is not Node node || !node.IsInGroup("relief_surface")) return;
			var at = hit["position"].AsVector3();
			float d = _pos.DistanceTo(at);
			if (!terrain && stop && d >= contact.Distance - .05f) return;
			stop = true; showImpact = true;
			contact = new ShotContact { Distance = d, Position = C(at), Normal = C(hit["normal"].AsVector3()), Surface = ShotSurface.Wall, SurfaceId = -1 };
		}

		public override void _Process(double delta)
		{
			_now = Time.GetTicksMsec() / 1000.0;
			while (_points.Count > 0 && _now - _points[0].Born > TrailSeconds) _points.RemoveAt(0);
			if (_points.Count == 0 && _stopped) { QueueFree(); return; }
			Rebuild();
		}

		/// <summary>Reconstruit le ruban (face à la caméra) : large et brillant près de la balle, fin et transparent à l'arrière.</summary>
		private void Rebuild()
		{
			_mesh.ClearSurfaces();
			if (_points.Count < 1) return;
			var cam = GetViewport().GetCamera3D();
			Vector3 camPos = cam != null ? cam.GlobalPosition : Vector3.Zero;

			// Interpoler les positions déjà vérifiées évite de dépasser visuellement une paroi entre deux ticks.
			Vector3 head = _pos;
			if (!_stopped && _collision == null) head += _vel * (float)(Engine.GetPhysicsInterpolationFraction() / Engine.PhysicsTicksPerSecond);
			else if (!_stopped) head = _previousVisualPos.Lerp(_points[^1].Pos, (float)Engine.GetPhysicsInterpolationFraction());

			if (_bolt != null) { _bolt.Visible = !_stopped; _bolt.Position = head; }

			int n = _points.Count + (_stopped || _collision != null ? 0 : 1);
			if (n < 2) return;
			_mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
			var smoke = new Color(0.82f, 0.84f, 0.88f);
			for (int i = 0; i < n; i++)
			{
				bool isHead = !_stopped && i == n - 1;
				Vector3 p = isHead ? head : _points[i].Pos;
				Vector3 a = i > 0 ? (i - 1 == _points.Count ? head : _points[i - 1].Pos) : p;
				Vector3 b = i < n - 1 ? (!_stopped && i + 1 == n - 1 ? head : _points[i + 1].Pos) : p;
				Vector3 tangent = (b - a);
				if (tangent.LengthSquared() < 1e-8f) tangent = _vel;
				tangent = tangent.Normalized();
				Vector3 side = tangent.Cross((camPos - p).Normalized());
				side = side.LengthSquared() < 1e-8f ? Vector3.Right : side.Normalized();

				double age = isHead ? 0.0 : _now - _points[i].Born;
				float life = Mathf.Clamp(1f - (float)(age / TrailSeconds), 0f, 1f);
				float old = 1f - life;
				// la fumée s'élargit en vieillissant ; fine et dense à la tête
				float width = HeadWidth * _size + SmokeSpread * Mathf.Pow(old, 1.2f);
				float dist = isHead ? (_points.Count > 0 ? _points[^1].Dist + _points[^1].Pos.DistanceTo(head) : 0f) : _points[i].Dist;
				// presque blanc-gris, avec la couleur de la munition près de la balle
				Color c = smoke.Lerp(_color, Mathf.Pow(life, 3f) * 0.85f);
				c.A = Mathf.Pow(life, 1.3f) * 0.6f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp(dist / 5f, 0f, 1f)); // la fumée naît au canon
				_mesh.SurfaceSetColor(c); _mesh.SurfaceSetUV(new Vector2(0f, dist)); _mesh.SurfaceAddVertex(p + side * width * 0.5f);
				_mesh.SurfaceSetColor(c); _mesh.SurfaceSetUV(new Vector2(1f, dist)); _mesh.SurfaceAddVertex(p - side * width * 0.5f);
			}
			_mesh.SurfaceEnd();
		}

		private void Spark()
		{
			var spark = new MeshInstance3D
			{
				Mesh = new SphereMesh { Radius = 0.08f, Height = 0.16f, RadialSegments = 8, Rings = 4 },
				MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = _color.Lerp(Colors.White, 0.5f) },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				TopLevel = true,
			};
			AddChild(spark);
			spark.GlobalPosition = _pos;
			var tween = CreateTween();
			tween.TweenProperty(spark, "scale", Vector3.One * 0.1f, 0.15f);
			tween.TweenCallback(Callable.From(spark.QueueFree));
		}
		private static Vec3 C(Vector3 v) => new Vec3(v.X, v.Y, v.Z);
		private static Vector3 V(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
	}
}
