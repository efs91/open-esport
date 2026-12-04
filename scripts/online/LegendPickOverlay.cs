using System;
using System.Collections.Generic;
using Godot;
using OpenEsport.Core;
using Openesport.Menus;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Phase de choix des légendes (<see cref="MatchPhase.Picking"/>) : les portraits des légendes en bas, la légende choisie en grand au centre-gauche
	/// (même animation de repos que le sélecteur du menu), sa fiche à droite, le compte à rebours en gros en haut à droite.
	/// Clic gauche sur un portrait : choisir (ou changer) ; clic droit : annuler son choix. Une légende prise par un coéquipier est bloquée.
	/// Le serveur arbitre : l'écran envoie les clics (<see cref="CommandType.PickLegend"/>) et affiche la liste des joueurs qu'il renvoie.
	/// </summary>
	public partial class LegendPickOverlay : CanvasLayer
	{
		/// <summary>Envoie un choix au serveur (identifiant de la légende, 0 = annuler).</summary>
		public Action<byte> Send;

		private const float IconSize = 104f;

		private Label _timer, _name, _role, _bio, _empty, _teamLine;
		private VBoxContainer _sheet, _abilities;
		private Node3D _turntable;
		private CharacterAnimator _animator;
		private Camera3D _camera;
		private SubViewportContainer _previewBox;
		private double _spin;
		private readonly Dictionary<byte, (Control icon, StyleBoxFlat frame, Label state, TextureRect picture)> _icons = new();
		private byte _mine = 255;
		/// <summary>Légende survolée par la souris : montrée en aperçu (modèle et fiche) sans être choisie ; 0 = aucune.</summary>
		private byte _hovered;
		private byte _shown = 255;

		public LegendPickOverlay() { Layer = 110; }

		public override void _Ready()
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			var root = new Control { Theme = MenuStyle.SharedTheme, MouseFilter = Control.MouseFilterEnum.Stop };
			root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			AddChild(root);
			root.AddChild(MenuStyle.Backdrop());

			// la légende choisie, en grand, au centre-gauche
			var preview = BuildPreview();
			preview.AnchorLeft = 0.04f; preview.AnchorRight = 0.56f; preview.AnchorTop = 0.08f; preview.AnchorBottom = 0.69f;
			root.AddChild(preview);
			_empty = new Label { Text = I18n.T("Choisis ta légende"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
			_empty.AddThemeFontSizeOverride("font_size", 44);
			_empty.AnchorLeft = 0.04f; _empty.AnchorRight = 0.56f; _empty.AnchorTop = 0.08f; _empty.AnchorBottom = 0.69f;
			root.AddChild(_empty);

			// titre en haut à gauche, compte à rebours en gros en haut à droite
			var title = new Label { Text = I18n.T("Choisis ta légende"), Position = new Vector2(40, 24), MouseFilter = Control.MouseFilterEnum.Ignore };
			title.AddThemeFontSizeOverride("font_size", 30);
			root.AddChild(title);
			_timer = new Label { HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = Control.MouseFilterEnum.Ignore };
			_timer.AddThemeFontSizeOverride("font_size", 96);
			_timer.AddThemeColorOverride("font_color", new Color("ffd166"));
			_timer.AddThemeColorOverride("font_outline_color", Colors.Black);
			_timer.AddThemeConstantOverride("outline_size", 10);
			_timer.AnchorLeft = 1f; _timer.AnchorRight = 1f;
			_timer.OffsetLeft = -360; _timer.OffsetRight = -40; _timer.OffsetTop = 10;
			root.AddChild(_timer);

			// fiche de la légende, à droite
			_sheet = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			_sheet.AddThemeConstantOverride("separation", 6);
			_sheet.AnchorLeft = 0.56f; _sheet.AnchorRight = 0.97f; _sheet.AnchorTop = 0.17f; _sheet.AnchorBottom = 0.68f;
			root.AddChild(_sheet);
			_name = new Label(); _name.AddThemeFontSizeOverride("font_size", 50); _sheet.AddChild(_name);
			_role = new Label(); _role.AddThemeFontSizeOverride("font_size", 22); _sheet.AddChild(_role);
			_bio = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
			_bio.AddThemeFontSizeOverride("font_size", 16);
			_bio.AddThemeColorOverride("font_color", MenuStyle.Muted);
			_sheet.AddChild(_bio);
			_abilities = new VBoxContainer();
			_abilities.AddThemeConstantOverride("separation", 6);
			_sheet.AddChild(_abilities);

			// en bas : l'équipe, puis les portraits
			var bottom = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
			bottom.AddThemeConstantOverride("separation", 10);
			bottom.AnchorLeft = 0f; bottom.AnchorRight = 1f; bottom.AnchorTop = 1f; bottom.AnchorBottom = 1f;
			bottom.OffsetTop = -IconSize - 120; bottom.OffsetBottom = -18;
			root.AddChild(bottom);
			_teamLine = new Label { HorizontalAlignment = HorizontalAlignment.Center };
			_teamLine.AddThemeFontSizeOverride("font_size", 17);
			bottom.AddChild(_teamLine);
			var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
			row.AddThemeConstantOverride("separation", 12);
			bottom.AddChild(row);
			for (byte id = 1; id <= Legends.Count; id++) row.AddChild(Icon(id));
			var hint = new Label { Text = I18n.T("Clic gauche : choisir une légende (ou en changer)   ·   Clic droit : annuler ton choix   ·   Une légende prise par un coéquipier est bloquée"), HorizontalAlignment = HorizontalAlignment.Center };
			hint.AddThemeColorOverride("font_color", MenuStyle.Muted);
			hint.AddThemeFontSizeOverride("font_size", 14);
			bottom.AddChild(hint);

			ShowCurrent();
		}

		/// <summary>Un portrait cliquable : image de la légende, cadre à sa couleur, nom ou « prise par … » dessous.</summary>
		private Control Icon(byte id)
		{
			var info = LegendCatalog.Get((LegendId)id);
			var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			box.AddThemeConstantOverride("separation", 4);
			var frame = new StyleBoxFlat { BgColor = new Color(0.1f, 0.12f, 0.16f, 0.95f), BorderColor = new Color(info.Color, 0.4f) };
			frame.SetBorderWidthAll(3); frame.SetCornerRadiusAll(6);
			var panel = new PanelContainer { CustomMinimumSize = new Vector2(IconSize, IconSize), MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand, TooltipText = info.Name + " — " + info.Role };
			panel.AddThemeStyleboxOverride("panel", frame);
			var picture = new TextureRect { Texture = Portrait((LegendId)id), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = Control.MouseFilterEnum.Ignore };
			panel.AddChild(picture);
			box.AddChild(panel);
			var state = new Label { HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(IconSize, 0), ClipText = true };
			state.AddThemeFontSizeOverride("font_size", 14);
			box.AddChild(state);
			// survol : aperçu de la légende (pas un choix) ; en sortant, on revient à la légende choisie
			panel.MouseEntered += () => { _hovered = id; ShowCurrent(); };
			panel.MouseExited += () => { if (_hovered == id) { _hovered = 0; ShowCurrent(); } };
			panel.GuiInput += e =>
			{
				if (e is not InputEventMouseButton b || !b.Pressed) return;
				if (b.ButtonIndex == MouseButton.Left) Send?.Invoke(id);
				else if (b.ButtonIndex == MouseButton.Right) Send?.Invoke(0);
				panel.AcceptEvent();
			};
			_icons[id] = (panel, frame, state, picture);
			return box;
		}

		private static Texture2D Portrait(LegendId id)
		{
			var d = Legends.Get(id);
			string path = d == null ? null : $"res://assets/legends/{d.Key}/{d.Key}_portrait.png";
			return path != null && ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
		}

		/// <summary>Montre la légende choisie (modèle et fiche) ; 0 = rien de choisi.</summary>
		/// <summary>Montre la légende survolée s'il y en a une, sinon celle choisie.</summary>
		private void ShowCurrent()
		{
			byte id = _hovered != 0 ? _hovered : _mine == 255 ? (byte)0 : _mine;
			if (id == _shown) return;
			_shown = id;
			ShowLegend(id);
		}

		private void ShowLegend(byte id)
		{
			var info = id != 0 ? LegendCatalog.Get((LegendId)id) : null;
			_sheet.Visible = info != null;
			_previewBox.Visible = info != null;
			_empty.Visible = info == null;
			if (info == null) return;
			_name.Text = info.Name.ToUpperInvariant();
			_name.AddThemeColorOverride("font_color", info.Color);
			_role.Text = info.Role;
			_bio.Text = info.Bio;
			foreach (var c in _abilities.GetChildren()) c.QueueFree();
			if (info.PassiveName != null) AddAbility(I18n.T("Passive"), info.PassiveName, info.PassiveText, info.Color, "");
			AddAbility(I18n.T("Tactique"), info.TacticalName, info.TacticalText, info.Color, KeyOf(InputManager.Actions.TACTICAL));
			AddAbility(I18n.T("Ultime"), info.UltimateName, info.UltimateText, info.Color, KeyOf(InputManager.Actions.ULTIMATE));
			ShowModel(id);
		}

		private static string KeyOf(string action)
		{
			foreach (var e in InputMap.ActionGetEvents(action))
				if (e is InputEventKey k) { var code = k.Keycode != Key.None ? k.Keycode : k.PhysicalKeycode; if (code != Key.None) return OS.GetKeycodeString(code); }
			return "";
		}

		private void AddAbility(string kind, string name, string text, Color color, string key)
		{
			var box = new VBoxContainer();
			box.AddThemeConstantOverride("separation", 2);
			var head = new Label { Text = kind.ToUpperInvariant() + (key.Length > 0 ? $"  [{key}]" : "") + "  —  " + name };
			head.AddThemeFontSizeOverride("font_size", 16);
			head.AddThemeColorOverride("font_color", color);
			box.AddChild(head);
			var t = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			t.AddThemeFontSizeOverride("font_size", 14);
			box.AddChild(t);
			_abilities.AddChild(box);
		}

		private Control BuildPreview()
		{
			var container = new SubViewportContainer { Stretch = true, MouseFilter = Control.MouseFilterEnum.Stop };
			_previewBox = container;
			var vp = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, HandleInputLocally = false, TransparentBg = true };
			container.AddChild(vp);
			vp.AddChild(new WorldEnvironment { Environment = new Godot.Environment { AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.7f } });
			vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-40, 35, 0), LightEnergy = 1.1f, ShadowEnabled = true });
			vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-20, -140, 0), LightEnergy = 0.35f });
			vp.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.85f, BottomRadius = 0.85f, Height = 0.04f, RadialSegments = 48 }, Position = new Vector3(0, -0.02f, 0),
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.06f, 0.09f, 0.75f), Roughness = 0.9f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha }
			});
			_turntable = new Node3D();
			vp.AddChild(_turntable);
			_camera = new Camera3D { Current = true, Fov = 32f, Position = new Vector3(0, 0.95f, 4.6f) };
			vp.AddChild(_camera);
			container.GuiInput += e => { if (e is InputEventMouseMotion m && (m.ButtonMask & MouseButtonMask.Left) != 0) _spin -= m.Relative.X * 0.01f; };
			return container;
		}

		private void ShowModel(byte id)
		{
			if (_animator != null && GodotObject.IsInstanceValid(_animator)) { if (_animator.Legend == id) return; _animator.QueueFree(); }
			_animator = new CharacterAnimator { Legend = id, UseNinjaIdle = true };
			_turntable.AddChild(_animator);
			_spin = 0;
		}

		public override void _Process(double delta)
		{
			if (_animator == null || !GodotObject.IsInstanceValid(_animator)) return;
			_animator.Tick(Vector3.Zero, true, false, delta);
			_turntable.Rotation = new Vector3(0, (float)_spin + Mathf.Pi, 0);
			if (_camera != null && _previewBox != null && _previewBox.Size.Y > 1f)
			{
				float aspect = _previewBox.Size.X / _previewBox.Size.Y;
				float t = Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f));
				float distance = Mathf.Max(1.1f / t, 0.9f / (t * Mathf.Max(aspect, 0.2f)));
				_camera.Position = new Vector3(0, 0.95f, distance);
			}
		}

		/// <summary>Met l'écran à jour : secondes restantes et choix des joueurs de mon équipe (liste des joueurs envoyée par le serveur).</summary>
		public void Refresh(IReadOnlyList<RosterEntry> roster, ushort me, byte myTeam, int secondsLeft)
		{
			_timer.Text = secondsLeft > 0 ? secondsLeft.ToString() : "";
			_timer.AddThemeColorOverride("font_color", secondsLeft <= 5 ? new Color("ff6b6b") : new Color("ffd166"));
			var takenBy = new Dictionary<byte, string>();
			byte mine = 0;
			var team = new List<string>();
			foreach (var r in roster)
			{
				if (r.Team != myTeam) continue;
				if (r.Id == me) mine = r.Legend;
				else if (r.Legend != 0 && !takenBy.ContainsKey(r.Legend)) takenBy[r.Legend] = r.Name;
				var info = r.Legend != 0 ? LegendCatalog.Get((LegendId)r.Legend) : null;
				team.Add((r.Id == me ? I18n.T("Toi") : r.Name) + " : " + (info != null ? info.Name : r.IsBot ? I18n.T("choisit après les joueurs") : I18n.T("choisit…")));
			}
			_teamLine.Text = I18n.T("Ton équipe") + "   ·   " + string.Join("   ·   ", team);
			if (mine != _mine) { _mine = mine; ShowCurrent(); }
			foreach (var kv in _icons)
			{
				var info = LegendCatalog.Get((LegendId)kv.Key);
				var (icon, frame, state, picture) = kv.Value;
				if (kv.Key == mine)
				{
					frame.BorderColor = info.Color; frame.SetBorderWidthAll(5);
					picture.Modulate = Colors.White;
					state.Text = info.Name; state.AddThemeColorOverride("font_color", info.Color);
				}
				else if (takenBy.TryGetValue(kv.Key, out string who))
				{
					frame.BorderColor = new Color(0.3f, 0.3f, 0.3f, 0.6f); frame.SetBorderWidthAll(3);
					picture.Modulate = new Color(0.35f, 0.35f, 0.35f, 0.8f);
					state.Text = "🔒 " + who; state.AddThemeColorOverride("font_color", MenuStyle.Muted);
				}
				else
				{
					frame.BorderColor = new Color(info.Color, 0.4f); frame.SetBorderWidthAll(3);
					picture.Modulate = Colors.White;
					state.Text = info.Name; state.AddThemeColorOverride("font_color", Colors.White);
				}
			}
		}
	}
}
