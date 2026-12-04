using Godot;

namespace Openesport.Online
{
	/// <summary>128 impacts au maximum, dans un seul MultiMesh ; aucun objet ni tween créé à chaque impact.</summary>
	public partial class ShotImpacts : Node3D
	{
		private const int Capacity = 128;
		private struct Mark
		{
			public bool Active;
			public ShotSurface Surface;
			public int Id;
			public double Born;
			public float Duration, Diameter;
			public Transform3D Transform;
		}
		private readonly Mark[] _marks = new Mark[Capacity];
		private int _next;
		private MultiMesh _mesh;
		public ShotCollision Collision { get; set; }

		private const string ImpactShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, blend_mix;
varying vec4 effect;
void vertex() { effect = INSTANCE_CUSTOM; }
void fragment() {
	vec2 p = (UV - vec2(0.5)) * 2.0;
	float r = length(p);
	float angle = atan(p.y, p.x);
	float age = effect.g;
	float alpha;
	vec3 tint;
	if (effect.r < 0.5) {
		float edge = r + sin(angle * 9.0) * 0.07 + sin(angle * 17.0) * 0.03;
		alpha = (1.0 - smoothstep(0.65, 0.95, edge)) * 0.92;
		tint = mix(vec3(0.025), vec3(0.25, 0.22, 0.18), smoothstep(0.25, 0.7, edge));
		tint += vec3(1.0, 0.65, 0.2) * max(0.0, 1.0 - age * 45.0) * (1.0 - r);
	} else if (effect.r < 1.5) {
		float cracks = pow(max(0.0, cos(angle * 7.0 + r * 2.0)), 30.0);
		float ring = 1.0 - smoothstep(0.025, 0.08, abs(r - 0.35));
		alpha = max(cracks * (1.0 - smoothstep(0.45, 0.95, r)), ring * 0.7);
		tint = vec3(0.72, 0.94, 1.0);
	} else {
		float ring = 1.0 - smoothstep(0.035, 0.12, abs(r - mix(0.15, 0.85, age)));
		float flash = (1.0 - smoothstep(0.0, 0.3, r)) * max(0.0, 1.0 - age * 5.0);
		alpha = max(ring, flash);
		tint = vec3(0.35, 0.8, 1.0);
	}
	ALBEDO = tint;
	EMISSION = effect.r > 1.5 ? tint * 1.8 : vec3(0.0);
	ALPHA = alpha * COLOR.a;
}";

		public override void _Ready()
		{
			TopLevel = true; GlobalTransform = Transform3D.Identity;
			_mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true,
				Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = Capacity,
				CustomAabb = new Aabb(new Vector3(-8192, -8192, -8192), new Vector3(16384, 16384, 16384)) };
			AddChild(new MultiMeshInstance3D { Multimesh = _mesh, MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = ImpactShader } },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			for (int i = 0; i < Capacity; i++) Hide(i);
		}

		public void Spawn(ShotContact contact)
		{
			if (_mesh == null) return;
			int i = _next; _next = (_next + 1) % Capacity;
			var normal = V(contact.Normal).Normalized();
			if (normal.LengthSquared() < .5f) normal = Vector3.Up;
			var up = Mathf.Abs(normal.Dot(Vector3.Up)) > .95f ? Vector3.Right : Vector3.Up;
			var right = up.Cross(normal).Normalized();
			var basis = new Basis(right, normal.Cross(right).Normalized(), normal);
			_marks[i] = new Mark { Active = true, Surface = contact.Surface, Id = contact.SurfaceId, Born = Time.GetTicksMsec() / 1000.0,
				Duration = contact.Surface == ShotSurface.Shield ? .4f : contact.Surface == ShotSurface.Glass ? 5f : 10f,
				Diameter = contact.Surface == ShotSurface.Shield ? .8f : contact.Surface == ShotSurface.Glass ? .32f : .18f,
				Transform = new Transform3D(basis, V(contact.Position) + normal * .012f) };
			Draw(i, 0f);
		}

		public override void _Process(double delta)
		{
			double now = Time.GetTicksMsec() / 1000.0;
			for (int i = 0; i < Capacity; i++)
			{
				ref var mark = ref _marks[i];
				if (!mark.Active) continue;
				float age = (float)(now - mark.Born) / mark.Duration;
				if (age >= 1f || (Collision != null && !Collision.SurfaceExists(mark.Surface, mark.Id))) { mark.Active = false; Hide(i); }
				else Draw(i, age);
			}
		}

		private void Draw(int i, float age)
		{
			var mark = _marks[i];
			var t = mark.Transform;
			t.Basis = t.Basis.Scaled(Vector3.One * mark.Diameter);
			_mesh.SetInstanceTransform(i, t);
			_mesh.SetInstanceColor(i, new Color(1, 1, 1, 1f - Mathf.SmoothStep(.65f, 1f, age)));
			_mesh.SetInstanceCustomData(i, new Color((float)mark.Surface, age, 0, 0));
		}
		private void Hide(int i) { _mesh.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero)); _mesh.SetInstanceColor(i, new Color(0, 0, 0, 0)); }
		private static Vector3 V(OpenEsport.Core.Vec3 v) => new Vector3(v.X, v.Y, v.Z);
	}
}
