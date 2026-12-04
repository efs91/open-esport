using Godot;

namespace Openesport.Online
{
	/// <summary>
	/// Aperçu de la tyrolienne de Tether pendant qu'il vise : câble translucide du départ (au-dessus de lui) à l'arrivée, et l'accroche marquée.
	/// Jaune : le câble accroche, le tir le pose ; rouge : rien à portée (ou trop près), le tir ne fait rien.
	/// </summary>
	public partial class ZiplinePreview : Node3D
	{
		private static readonly Color Ok = new Color(0.98f, 0.8f, 0.15f), Bad = new Color(1f, 0.25f, 0.2f);
		private MeshInstance3D _cable, _end, _start;
		private StandardMaterial3D _mat;

		public override void _Ready()
		{
			TopLevel = true;
			_mat = new StandardMaterial3D
			{
				AlbedoColor = Ok with { A = 0.45f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				EmissionEnabled = true, Emission = Ok, NoDepthTest = false, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			_cable = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 1f, RadialSegments = 8, Rings = 1 }, MaterialOverride = _mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			_end = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.35f, Height = 0.7f }, MaterialOverride = _mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			_start = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f }, MaterialOverride = _mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			AddChild(_cable); AddChild(_end); AddChild(_start);
		}

		public void Show(Vector3 a, Vector3 b, bool ok)
		{
			if (_cable == null) return;
			Visible = true;
			var c = ok ? Ok : Bad;
			_mat.AlbedoColor = c with { A = ok ? 0.45f : 0.35f };
			_mat.Emission = c;
			var d = b - a;
			float len = d.Length();
			_cable.Visible = len > 0.05f;
			if (_cable.Visible)
			{
				var up = d / len;
				var side = Mathf.Abs(up.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
				var x = up.Cross(side).Normalized();
				var z = x.Cross(up).Normalized();
				_cable.GlobalTransform = new Transform3D(new Basis(x, up * len, z), (a + b) * 0.5f);
			}
			_start.GlobalPosition = a;
			_end.GlobalPosition = b;
			float pulse = 1f + 0.15f * Mathf.Sin((float)Time.GetTicksMsec() * 0.008f);
			_end.Scale = Vector3.One * pulse;
		}
	}
}
