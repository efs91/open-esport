using System;
using Godot;
using OpenEsport.Core;
using Openesport.Online;
using Openesport.Utils;

namespace Openesport.Menus
{
	/// <summary>
	/// Choix de la légende (parties « avec légendes ») : la liste à gauche, la légende en 3D au centre, son rôle et ses capacités à droite.
	/// « Jouer avec cette légende » lance la partie (<see cref="OnPlay"/>), sinon « Choisir cette légende » la mémorise (lobby d'un tournoi).
	/// </summary>
	public partial class LegendPanel : CanvasLayer
	{
		public Action OnPlay;
		public event Action Closed;

		private byte _legend;
		private Node3D _turntable;
		private CharacterAnimator _animator;
		private Camera3D _camera;
		private SubViewportContainer _previewBox;
		private double _spin;
		private Label _name, _role, _bio;
		private VBoxContainer _abilities;
		private readonly System.Collections.Generic.Dictionary<byte, Button> _buttons = new();

		public LegendPanel() { Layer = 120; }

		public override void _Ready()
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			_legend = MatchSettings.Legend;
			var root = new Control { Theme = MenuStyle.SharedTheme };
			root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			MenuStyle.FitToScreen(root);      // tout tient à l'écran, quelle que soit la résolution
			AddChild(root);
			root.AddChild(MenuStyle.Backdrop());
			var margin = new MarginContainer();
			margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 24);
			root.AddChild(margin);
			var page = new VBoxContainer();
			page.AddThemeConstantOverride("separation", 14);
			margin.AddChild(page);

			var title = new Label { Text = OnPlay != null ? I18n.T("Choisis ta légende") : I18n.T("Légendes") };
			title.AddThemeFontSizeOverride("font_size", 40);
			page.AddChild(title);

			var body = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
			body.AddThemeConstantOverride("separation", 18);
			page.AddChild(body);

			// liste
			var list = new VBoxContainer { CustomMinimumSize = new Vector2(260, 0) };
			list.AddThemeConstantOverride("separation", 8);
			for (byte id = 1; id <= Legends.Count; id++)
			{
				var info = LegendCatalog.Get((LegendId)id);
				byte l = id;
				var b = new Button { Text = info.Name + "\n" + info.Role, ToggleMode = true, CustomMinimumSize = new Vector2(0, 72), Alignment = HorizontalAlignment.Left };
				b.AddThemeFontSizeOverride("font_size", 18);
				b.AddThemeColorOverride("font_pressed_color", info.Color);
				b.Pressed += () => Select(l);
				list.AddChild(b);
				_buttons[id] = b;
			}
			body.AddChild(list);

			body.AddChild(BuildPreview());

			// fiche
			var sheet = new VBoxContainer { CustomMinimumSize = new Vector2(420, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
			sheet.AddThemeConstantOverride("separation", 10);
			_name = new Label(); _name.AddThemeFontSizeOverride("font_size", 34); sheet.AddChild(_name);
			_role = new Label(); _role.AddThemeFontSizeOverride("font_size", 18); sheet.AddChild(_role);
			_bio = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(420, 0) };
			_bio.AddThemeColorOverride("font_color", MenuStyle.Muted);
			sheet.AddChild(_bio);
			_abilities = new VBoxContainer();
			_abilities.AddThemeConstantOverride("separation", 10);
			sheet.AddChild(_abilities);
			sheet.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
			var choose = new Button { ThemeTypeVariation = "MenuPrimary", Text = OnPlay != null ? I18n.T("Jouer avec cette légende") : I18n.T("Choisir cette légende"), CustomMinimumSize = new Vector2(0, 52) };
			choose.AddThemeFontSizeOverride("font_size", 20);
			choose.Pressed += Choose;
			sheet.AddChild(choose);
			var back = new Button { Text = I18n.T("Retour"), CustomMinimumSize = new Vector2(0, 40) };
			back.Pressed += () => { Closed?.Invoke(); QueueFree(); };
			sheet.AddChild(back);
			body.AddChild(sheet);

			Select(_legend);
		}

		private void Choose()
		{
			MatchSettings.Legend = _legend;
			var play = OnPlay;
			QueueFree();
			if (play != null) play();
			else Closed?.Invoke();
		}

		private void Select(byte id)
		{
			_legend = id;
			foreach (var kv in _buttons) kv.Value.SetPressedNoSignal(kv.Key == id);
			var info = LegendCatalog.Get((LegendId)id);
			_name.Text = info.Name;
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
			head.AddThemeFontSizeOverride("font_size", 17);
			head.AddThemeColorOverride("font_color", color);
			box.AddChild(head);
			var t = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(420, 0) };
			t.AddThemeFontSizeOverride("font_size", 15);
			box.AddChild(t);
			_abilities.AddChild(box);
		}

		private Control BuildPreview()
		{
			var container = new SubViewportContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, Stretch = true };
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
				float distance = Mathf.Max(1.3f / t, 0.9f / (t * Mathf.Max(aspect, 0.2f)));
				_camera.Position = new Vector3(0, 0.95f, distance);
			}
		}
	}
}
