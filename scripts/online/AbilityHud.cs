using Godot;
using OpenEsport.Core;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Capacités de la légende, en bas de l'écran : tactique (charges, recharge en cadran) et ultime (pourcentage), avec leurs touches.
	/// Pendant la pose d'une faille, la distance restante. Dans le vide, l'écran se teinte de violet.
	/// </summary>
	public partial class AbilityHud : Control
	{
		private const float Box = 64f, Gap = 14f;
		private LegendId _legend;
		private int _charges, _maxCharges;
		private float _tacLeft, _tacTotal, _ult;
		private string _tacKey = "A", _ultKey = "W", _note = "";
		private Color _color = Colors.White;
		private ColorRect _tint;

		public override void _Ready()
		{
			MouseFilter = MouseFilterEnum.Ignore;
			SetAnchorsPreset(LayoutPreset.CenterBottom);
			OffsetLeft = -(Box * 2f + Gap) * 0.5f - 230f; OffsetRight = OffsetLeft + Box * 2f + Gap;
			OffsetTop = -Box - 36f; OffsetBottom = -36f;
			Visible = false;
		}

		/// <summary>Écran teinté pendant la traversée du vide (créé à côté du HUD).</summary>
		public void AttachTint(Node parent)
		{
			_tint = new ColorRect { Color = new Color(0.45f, 0.2f, 0.85f, 0f), MouseFilter = MouseFilterEnum.Ignore };
			_tint.SetAnchorsPreset(LayoutPreset.FullRect);
			parent.AddChild(_tint);
		}

		public void Set(in PlayerState s, bool show)
		{
			Visible = show && s.Legend != 0;
			if (_tint != null) _tint.Color = _tint.Color with { A = !show ? 0f : s.RiftDur > 0f ? 0.38f : LegendSim.PhaseActive(s) ? 0.22f : 0f };      // traversée d'une faille : vide plus marqué
			if (!Visible) return;
			var id = (LegendId)s.Legend;
			if (id != _legend)
			{
				_legend = id;
				var info = LegendCatalog.Get(id);
				_color = info?.Color ?? Colors.White;
			}
			// relues à chaque image : elles suivent un changement des contrôles fait en cours de partie
			_tacKey = KeyName(InputManager.Actions.TACTICAL, "A");
			_ultKey = KeyName(InputManager.Actions.ULTIMATE, "W");
			_charges = s.TacCharges; _maxCharges = Legends.TacticalCharges(id);
			_tacLeft = s.TacCd; _tacTotal = Mathf.Max(0.1f, id == LegendId.Tether ? Legends.F("legend.tether.grappleCooldownMax") : Legends.TacticalCooldown(id));
			_ult = s.UltCharge;
			_note = s.RiftOn ? I18n.T("Faille : {0} m — {1} pour la refermer", Mathf.Max(0, Mathf.RoundToInt(Legends.F("legend.vesper.riftDistance") - s.RiftPath)), _ultKey)
				: s.UltAiming ? I18n.T("Tyrolienne : tirez pour la poser — {0} ou une arme pour annuler", _ultKey) : "";
			QueueRedraw();
		}

		private static string KeyName(string action, string fallback)
		{
			foreach (var e in InputMap.ActionGetEvents(action))
				if (e is InputEventKey k) { var code = k.Keycode != Key.None ? k.Keycode : k.PhysicalKeycode; if (code != Key.None) return OS.GetKeycodeString(code); }
			return fallback;
		}

		public override void _Draw()
		{
			var font = ThemeDB.FallbackFont;
			var dark = new Color(0.03f, 0.04f, 0.07f, 0.75f);
			// tactique
			var t = new Rect2(0, 0, Box, Box);
			DrawRect(t, dark);
			bool ready = _charges > 0;
			if (_tacLeft > 0f && _charges < _maxCharges)
			{
				float frac = 1f - Mathf.Clamp(_tacLeft / _tacTotal, 0f, 1f);
				DrawRect(new Rect2(0, Box * (1f - frac), Box, Box * frac), _color with { A = ready ? 0.35f : 0.22f });
			}
			DrawRect(t, ready ? _color : new Color(0.5f, 0.5f, 0.55f), false, 2.5f);
			DrawString(font, new Vector2(0, Box * 0.5f + 8f), ready ? "◆" : Mathf.CeilToInt(_tacLeft).ToString(), HorizontalAlignment.Center, Box, ready ? 26 : 22, ready ? _color : Colors.White);
			if (_maxCharges > 1) DrawString(font, new Vector2(4, 16), _charges.ToString(), HorizontalAlignment.Left, -1, 15, Colors.White);
			DrawString(font, new Vector2(0, Box + 18f), _tacKey, HorizontalAlignment.Center, Box, 15, new Color(1, 1, 1, 0.85f));
			// ultime
			var u = new Rect2(Box + Gap, 0, Box, Box);
			DrawRect(u, dark);
			DrawRect(new Rect2(u.Position.X, Box * (1f - _ult), Box, Box * _ult), _color with { A = _ult >= 1f ? 0.45f : 0.25f });
			DrawRect(u, _ult >= 1f ? _color : new Color(0.5f, 0.5f, 0.55f), false, 2.5f);
			DrawString(font, new Vector2(u.Position.X, Box * 0.5f + 8f), _ult >= 1f ? "★" : $"{Mathf.FloorToInt(_ult * 100f)}%", HorizontalAlignment.Center, Box, _ult >= 1f ? 28 : 18, _ult >= 1f ? _color : Colors.White);
			DrawString(font, new Vector2(u.Position.X, Box + 18f), _ultKey, HorizontalAlignment.Center, Box, 15, new Color(1, 1, 1, 0.85f));
			if (_note.Length > 0) DrawString(font, new Vector2(-60f, -10f), _note, HorizontalAlignment.Left, -1, 17, new Color(0.8f, 0.65f, 1f));
		}
	}
}
