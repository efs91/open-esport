using System;
using Godot;
using Openesport.Utils;
using A = Openesport.Utils.AudioSettings;

namespace Openesport.Menus
{
	/// <summary>
	/// Page « Son » (Paramètres) : volume général, musique et effets sonores. Les curseurs s'entendent tout de suite ;
	/// « Retour » (ou Échap) enregistre.
	/// </summary>
	public partial class SoundScreen : CanvasLayer
	{
		public event Action Closed;

		private AudioStreamPlayer _test;
		private double _lastTest;

		public SoundScreen() { Layer = 120; }

		public override void _Ready()
		{
			AddChild(MenuStyle.Backdrop());
			var center = new CenterContainer { Theme = MenuStyle.SharedTheme };
			center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			MenuStyle.FitToScreen(center);      // tout tient à l'écran, quelle que soit la résolution
			AddChild(center);
			var column = new VBoxContainer();
			column.AddThemeConstantOverride("separation", 10);
			center.AddChild(MenuStyle.Card(column, 560f, 18));

			var title = new Label { Text = I18n.T("Son"), HorizontalAlignment = HorizontalAlignment.Center };
			title.AddThemeFontSizeOverride("font_size", 24);
			column.AddChild(title);

			var grid = new GridContainer { Columns = 3 };
			grid.AddThemeConstantOverride("h_separation", 18);
			grid.AddThemeConstantOverride("v_separation", 12);
			column.AddChild(grid);
			Row(grid, I18n.T("Volume général"), A.Master, v => { A.SetMaster(v); Test(); });
			Row(grid, I18n.T("Musique"), A.Music, A.SetMusic);
			Row(grid, I18n.T("Effets sonores"), A.Effects, v => { A.SetEffects(v); Test(); });

			var close = new Button { Text = I18n.T("Retour"), CustomMinimumSize = new Vector2(200, 38), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
			close.Pressed += Close;
			column.AddChild(close);
			close.GrabFocus();

			// petit son de contrôle quand on bouge le volume général ou celui des effets
			_test = new AudioStreamPlayer { Stream = GD.Load<AudioStream>("res://assets/sounds/Weapon_Reload/shotgun_reload.mp3"), VolumeDb = -8f, Bus = A.EffectsBus };
			AddChild(_test);
		}

		private static void Row(GridContainer grid, string text, float value, Action<float> onChange)
		{
			grid.AddChild(new Label { Text = text, VerticalAlignment = VerticalAlignment.Center, CustomMinimumSize = new Vector2(170, 0) });
			var slider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = Mathf.Round(value * 100f), CustomMinimumSize = new Vector2(240, 28), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
			var pct = new Label { Text = $"{(int)slider.Value} %", CustomMinimumSize = new Vector2(56, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
			slider.ValueChanged += v => { pct.Text = $"{(int)v} %"; onChange((float)v / 100f); };
			grid.AddChild(slider);
			grid.AddChild(pct);
		}

		private void Test()
		{
			double now = Time.GetTicksMsec() / 1000.0;
			if (_test == null || now - _lastTest < 0.35) return;
			_lastTest = now;
			_test.Play();
		}

		public override void _Input(InputEvent e)
		{
			if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) { Close(); GetViewport().SetInputAsHandled(); }
		}

		private void Close()
		{
			A.Save();
			Closed?.Invoke();
			QueueFree();
		}
	}
}
