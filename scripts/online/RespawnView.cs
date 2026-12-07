using System.Collections.Generic;
using Godot;
using OpenEsport.Core;

namespace Openesport.Online
{
	/// <summary>
	/// Battle royale en équipe : les balises de réanimation de la carte (modèle Meshy et faisceau qui monte vers le ciel, visible de loin ;
	/// il clignote quand quelqu'un s'en sert) et les cartes de réanimation au sol (tout le monde les voit ; bleues pour mon équipe, rouges sinon).
	/// </summary>
	public partial class RespawnView : Node3D
	{
		private const string BeaconModel = "res://assets/models/respawn/balise_reanimation.glb";
		private const float BeaconHeight = 3.0f;
		private const float BeamHeight = 420f;

		private readonly List<Vector3> _beacons = new();
		private readonly List<StandardMaterial3D> _beams = new();
		private readonly HashSet<int> _active = new();
		private readonly Dictionary<ushort, Node3D> _cards = new();
		private StandardMaterial3D _friendCard, _foeCard;

		public IReadOnlyList<Vector3> Beacons => _beacons;

		/// <summary>Pose les balises de la carte (points <see cref="MapPointKind.RespawnBeacon"/>).</summary>
		public void Build(WorldData data)
		{
			var scene = ResourceLoader.Exists(BeaconModel) ? GD.Load<PackedScene>(BeaconModel) : null;
			foreach (var b in RespawnState.Beacons(data))
			{
				var root = new Node3D { Name = "Balise" + _beacons.Count, Position = new Vector3(b.Pos.X, b.Pos.Y, b.Pos.Z), Rotation = new Vector3(0, b.Yaw, 0) };
				AddChild(root);
				float top = BeaconHeight;
				if (scene != null)
				{
					var model = scene.Instantiate<Node3D>();
					root.AddChild(model);
					var box = Bounds(model);
					if (box.Size.Y > 0.01f)
					{
						float k = BeaconHeight / box.Size.Y;
						model.Scale = Vector3.One * k;
						model.Position = new Vector3(-box.GetCenter().X * k, -box.Position.Y * k, -box.GetCenter().Z * k);
					}
				}
				var mat = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
					BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
					AlbedoColor = new Color(0.25f, 0.9f, 1f, 0.55f), DisableReceiveShadows = true,
				};
				// le faisceau : un cœur fin et un halo plus large, du haut de la balise vers le ciel
				foreach (var (radius, alpha) in new[] { (0.16f, 1f), (0.55f, 0.35f) })
				{
					var m = (StandardMaterial3D)mat.Duplicate();
					m.AlbedoColor = mat.AlbedoColor with { A = mat.AlbedoColor.A * alpha };
					m.SetMeta("base_alpha", m.AlbedoColor.A);
					var beam = new MeshInstance3D
					{
						Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = BeamHeight, RadialSegments = 10, Rings = 1, CapTop = false, CapBottom = false },
						MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0, top + BeamHeight / 2f, 0),
						ExtraCullMargin = 50f,
					};
					root.AddChild(beam);
					_beams.Add(m);
				}
				_beacons.Add(root.Position);
			}
		}

		private static Godot.Aabb Bounds(Node3D root)
		{
			Godot.Aabb? all = null;
			foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false))
				if (n is MeshInstance3D mi && mi.Mesh != null)
				{
					var bb = root.GlobalTransform.AffineInverse() * mi.GlobalTransform * mi.GetAabb();
					all = all == null ? bb : all.Value.Merge(bb);
				}
			return all ?? new Godot.Aabb();
		}

		/// <summary>Cartes au sol et balises en cours d'utilisation (message du serveur).</summary>
		public void Apply(RespawnState state, byte myTeam, System.Func<int, string> nameOf)
		{
			_active.Clear();
			foreach (var b in state.ActiveBeacons) _active.Add(b);
			var live = new HashSet<ushort>();
			foreach (var c in state.Cards)
			{
				if (!c.OnGround) continue;
				live.Add(c.Owner);
				if (!_cards.TryGetValue(c.Owner, out var node) || !IsInstanceValid(node))
				{
					node = MakeCard(c.Team == myTeam, nameOf(c.Owner));
					AddChild(node);
					_cards[c.Owner] = node;
				}
				node.Position = new Vector3(c.Pos.X, c.Pos.Y, c.Pos.Z);
			}
			foreach (var id in new List<ushort>(_cards.Keys))
				if (!live.Contains(id)) { if (IsInstanceValid(_cards[id])) _cards[id].QueueFree(); _cards.Remove(id); }
		}

		private Node3D MakeCard(bool friend, string name)
		{
			_friendCard ??= new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.75f, 1f), EmissionEnabled = true, Emission = new Color(0.2f, 0.55f, 1f), EmissionEnergyMultiplier = 2.5f };
			_foeCard ??= new StandardMaterial3D { AlbedoColor = new Color(1f, 0.35f, 0.3f), EmissionEnabled = true, Emission = new Color(1f, 0.2f, 0.15f), EmissionEnergyMultiplier = 2f };
			var root = new Node3D { Name = "Carte" };
			var spin = new Node3D { Name = "Pivot", Position = new Vector3(0, 0.75f, 0) };
			root.AddChild(spin);
			spin.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.36f, 0.5f, 0.03f) }, MaterialOverride = friend ? _friendCard : _foeCard });
			spin.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.26f, 0.34f, 0.035f) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.White, EmissionEnabled = true, Emission = Colors.White, EmissionEnergyMultiplier = 0.6f } });
			// petite colonne de lumière pour la repérer
			root.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.18f, Height = 2.4f, RadialSegments = 8, CapTop = false, CapBottom = false },
				Position = new Vector3(0, 1.2f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled, AlbedoColor = (friend ? new Color(0.3f, 0.7f, 1f) : new Color(1f, 0.3f, 0.25f)) with { A = 0.35f } },
			});
			root.AddChild(new Label3D
			{
				Text = name, Position = new Vector3(0, 1.35f, 0), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 40, PixelSize = 0.006f, OutlineSize = 10,
				Modulate = friend ? new Color(0.7f, 0.9f, 1f) : new Color(1f, 0.6f, 0.55f), NoDepthTest = false,
			});
			return root;
		}

		public override void _Process(double delta)
		{
			float t = (float)(Time.GetTicksMsec() / 1000.0);
			for (int i = 0; i < _beams.Count; i++)
			{
				int beacon = i / 2;
				float a = (float)_beams[i].GetMeta("base_alpha");
				if (_active.Contains(beacon)) a *= Mathf.Sin(t * 14f) > 0f ? 1.6f : 0.15f;      // quelqu'un réanime ici : le faisceau clignote
				_beams[i].AlbedoColor = _beams[i].AlbedoColor with { A = Mathf.Min(1f, a) };
			}
			foreach (var c in _cards.Values)
				if (IsInstanceValid(c)) { var pivot = c.GetNode<Node3D>("Pivot"); pivot.Rotation = new Vector3(0, t * 1.6f, 0); pivot.Position = new Vector3(0, 0.75f + 0.06f * Mathf.Sin(t * 2.5f), 0); }
		}

		public bool IsActive(int beacon) => _active.Contains(beacon);
	}
}
