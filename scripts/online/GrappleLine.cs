using Godot;
using OpenEsport.Core;

namespace Openesport.Online
{
	/// <summary>
	/// Le grappin de Tether vu en jeu : le crochet (modèle à trois griffes) et la corde qui le relie à la main.
	/// En vol, la corde se déroule, molle et ondulante ; accroché, le crochet est planté dans la surface, griffes en avant, et la corde se tend
	/// (avec une vibration qui s'amortit) ; en retour, la corde ondule pendant que le crochet revient au poignet.
	/// </summary>
	public partial class GrappleLine : Node3D
	{
		public const string HookPath = "res://assets/legends/tether/grapple_hook.glb";
		/// <summary>De l'anneau (où la corde est attachée) à la pointe du crochet.</summary>
		private const float HookScale = 1.4f;
		private const float HookLength = 0.34f * HookScale;
		private const int Segments = 18, Sides = 6;
		private const float Radius = 0.011f;

		private Node3D _hook;
		private MeshInstance3D _rope;
		private ImmediateMesh _mesh;
		private GrapplePhase _phase;
		private float _phaseTime, _time;

		public override void _Ready()
		{
			var scene = ResourceLoader.Exists(HookPath) ? GD.Load<PackedScene>(HookPath) : null;
			_hook = scene?.Instantiate<Node3D>() ?? new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.02f, Height = HookLength } };
			_hook.Name = "Crochet";
			AddChild(_hook);
			foreach (var n in _hook.FindChildren("*", "GeometryInstance3D", true, false)) ((GeometryInstance3D)n).CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
			_mesh = new ImmediateMesh();
			_rope = new MeshInstance3D
			{
				Name = "Corde", Mesh = _mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.16f, 0.17f), Roughness = 0.85f, Metallic = 0.1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
			};
			AddChild(_rope);
			TopLevel = true;
		}

		/// <summary>Place le crochet et la corde. <paramref name="flight"/> : direction de vol du crochet (pendant le vol).</summary>
		public void Set(Vector3 hand, Vector3 hook, Vector3 flight, GrapplePhase phase, float delta)
		{
			if (_hook == null) return;
			_time += delta;
			if (phase != _phase) { _phase = phase; _phaseTime = 0f; }
			_phaseTime += delta;
			Visible = phase != GrapplePhase.None;
			if (!Visible) return;

			// orientation : en vol, dans le sens du vol ; accroché, dans l'axe de la corde (pointe dans la surface) ; en retour, la pointe loin de la main
			var along = phase == GrapplePhase.Flying && flight.LengthSquared() > 0.01f ? flight.Normalized() : (hook - hand).Normalized();
			if (along.LengthSquared() < 0.5f) along = Vector3.Forward;
			var up = Mathf.Abs(along.Dot(Vector3.Up)) > 0.97f ? Vector3.Right : Vector3.Up;
			var eye = phase == GrapplePhase.Attached ? hook - along * (HookLength * 0.8f) : hook - along * HookLength;
			_hook.GlobalTransform = new Transform3D(Basis.LookingAt(along, up).Scaled(Vector3.One * HookScale), eye);

			// la corde : de la main à l'anneau du crochet
			var d = eye - hand;
			float len = d.Length();
			_mesh.ClearSurfaces();
			if (len < 0.05f) return;
			var dir = d / len;
			var side = dir.Cross(Mathf.Abs(dir.Dot(Vector3.Up)) > 0.97f ? Vector3.Right : Vector3.Up).Normalized();
			float sag, wave;
			switch (phase)
			{
				case GrapplePhase.Flying: sag = 0.05f * len; wave = 0.07f; break;
				case GrapplePhase.Attached: sag = 0.004f * len; wave = 0.09f * Mathf.Exp(-_phaseTime * 9f); break;   // tendue : vibration qui s'amortit
				default: sag = 0.06f * len; wave = 0.1f; break;
			}
			var pts = new Vector3[Segments + 1];
			for (int i = 0; i <= Segments; i++)
			{
				float t = i / (float)Segments, bell = 4f * t * (1f - t);
				var p = hand + d * t + Vector3.Down * (sag * bell);
				p += side * (Mathf.Sin(t * Mathf.Pi * 3f - _time * 24f) * wave * bell);
				pts[i] = p;
			}
			_mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
			for (int i = 0; i < Segments; i++)
			{
				var a = pts[i]; var b = pts[i + 1];
				var axis = (b - a).Normalized();
				var n1 = axis.Cross(Mathf.Abs(axis.Dot(Vector3.Up)) > 0.97f ? Vector3.Right : Vector3.Up).Normalized();
				var n2 = axis.Cross(n1);
				for (int k = 0; k < Sides; k++)
				{
					float a0 = k * Mathf.Tau / Sides, a1 = (k + 1) * Mathf.Tau / Sides;
					var o0 = n1 * Mathf.Cos(a0) + n2 * Mathf.Sin(a0);
					var o1 = n1 * Mathf.Cos(a1) + n2 * Mathf.Sin(a1);
					var v00 = ToLocal(a + o0 * Radius); var v01 = ToLocal(a + o1 * Radius);
					var v10 = ToLocal(b + o0 * Radius); var v11 = ToLocal(b + o1 * Radius);
					_mesh.SurfaceSetNormal(o0); _mesh.SurfaceAddVertex(v00);
					_mesh.SurfaceSetNormal(o0); _mesh.SurfaceAddVertex(v10);
					_mesh.SurfaceSetNormal(o1); _mesh.SurfaceAddVertex(v11);
					_mesh.SurfaceSetNormal(o0); _mesh.SurfaceAddVertex(v00);
					_mesh.SurfaceSetNormal(o1); _mesh.SurfaceAddVertex(v11);
					_mesh.SurfaceSetNormal(o1); _mesh.SurfaceAddVertex(v01);
				}
			}
			_mesh.SurfaceEnd();
		}
	}
}
