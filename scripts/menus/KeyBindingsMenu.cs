using System;
using System.Collections.Generic;
using Godot;
using Openesport.Utils;

namespace Openesport.Menus
{
	/// <summary>
	/// Réglages des commandes : une touche par action (clic sur le bouton puis appui sur la nouvelle touche, Échap annule)
	/// et le mode de visée (maintenir ou basculer). Les choix sont sauvegardés et appliqués tout de suite.
	/// </summary>
	public partial class KeyBindingsMenu : CanvasLayer
	{
		public event Action Closed;

		private static readonly (string Action, string Label)[] Rows =
		{
			(InputManager.Actions.MOVE_FORWARD, /*T*/"Avancer"),
			(InputManager.Actions.MOVE_BACK, /*T*/"Reculer"),
			(InputManager.Actions.MOVE_LEFT, /*T*/"Aller à gauche"),
			(InputManager.Actions.MOVE_RIGHT, /*T*/"Aller à droite"),
			(InputManager.Actions.JUMP, /*T*/"Sauter"),
			(InputManager.Actions.SPRINT, /*T*/"Courir"),
			(InputManager.Actions.CROUCH, /*T*/"S'accroupir / glisser"),
			(InputManager.Actions.SHOOT, /*T*/"Tirer"),
			(InputManager.Actions.AIM, /*T*/"Viser"),
			(InputManager.Actions.RELOAD, /*T*/"Recharger"),
			(InputManager.Actions.INTERACT, /*T*/"Interagir / ramasser"),
			(InputManager.Actions.WEAPON_SLOT_1, /*T*/"Arme 1"),
			(InputManager.Actions.WEAPON_SLOT_2, /*T*/"Arme 2"),
			(InputManager.Actions.HOLSTER, /*T*/"Mains nues"),
			(InputManager.Actions.WEAPON_NEXT, /*T*/"Arme suivante"),
			(InputManager.Actions.WEAPON_PREV, /*T*/"Arme précédente"),
			(InputManager.Actions.INVENTORY, /*T*/"Inventaire"),
			(InputManager.Actions.USE_HEAL, /*T*/"Menu des soins (maintenir, souris) ; appui bref : soin de vie"),
			(InputManager.Actions.USE_SHIELD, /*T*/"Utiliser un soin (bouclier)"),
			(InputManager.Actions.USE_BOTH, /*T*/"Utiliser un soin (bouclier + vie)"),
			(InputManager.Actions.DROP_SHIELD, /*T*/"Jeter le bouclier"),
			(InputManager.Actions.GRENADE_MENU, /*T*/"Menu des grenades (maintenir, souris)"),
			(InputManager.Actions.THROW_GRENADE, /*T*/"Lancer la grenade choisie"),
			(InputManager.Actions.PING, /*T*/"Ping : désigner un endroit à l'équipe (Maj : danger)"),
			(InputManager.Actions.NEXT_GRENADE, /*T*/"Changer de grenade"),
			(InputManager.Actions.DROP_BOMB, /*T*/"Lâcher la bombe (Sabotage)"),
			(InputManager.Actions.TACTICAL, /*T*/"Légende : capacité tactique"),
			(InputManager.Actions.ULTIMATE, /*T*/"Légende : capacité ultime"),
		};

		private readonly Dictionary<string, Button> _buttons = new();
		private string _waiting;

		public KeyBindingsMenu() { Layer = 120; }

		public override void _Ready()
		{
			AddChild(MenuStyle.Backdrop());

			// toute la hauteur de l'écran, 1000 de large au plus : la liste prend la place qui reste et « Retour » est toujours visible, quelle que soit la fenêtre
			var frame = new Control { Theme = MenuStyle.SharedTheme };
			frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			MenuStyle.FitToScreen(frame);      // tout tient à l'écran, quelle que soit la résolution
			AddChild(frame);
			float width = Mathf.Min(1000f, GetViewport().GetVisibleRect().Size.X - 60f);
			var panel = new PanelContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0f, AnchorBottom = 1f, OffsetLeft = -width / 2f, OffsetRight = width / 2f, OffsetTop = 24f, OffsetBottom = -24f };
			frame.AddChild(panel);
			var margin = new MarginContainer();
			foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 20);
			panel.AddChild(margin);
			var column = new VBoxContainer();
			column.AddThemeConstantOverride("separation", 6);
			margin.AddChild(column);

			column.AddChild(new Label { Text = I18n.T("COMMANDES"), HorizontalAlignment = HorizontalAlignment.Center });

			// mode de visée
			var aimRow = new HBoxContainer();
			aimRow.AddChild(new Label { Text = I18n.T("Visée"), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
			var aim = new OptionButton { CustomMinimumSize = new Vector2(240, 0) };
			aim.AddItem(I18n.T("Basculer (un clic vise, un clic retire)"));
			aim.AddItem(I18n.T("Maintenir (visée tant que le bouton est tenu)"));
			aim.Select((int)GameSettings.Aim);
			aim.ItemSelected += i => GameSettings.Aim = (AimMode)i;
			aimRow.AddChild(aim);
			column.AddChild(aimRow);

			// sensibilité de la souris
			var sensRow = new HBoxContainer();
			sensRow.AddChild(new Label { Text = I18n.T("Sensibilité de la souris"), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
			var sensValue = new Label { Text = GameSettings.MouseSensitivity.ToString("0.0"), CustomMinimumSize = new Vector2(44, 0), HorizontalAlignment = HorizontalAlignment.Right };
			var sens = new HSlider { MinValue = 0.2, MaxValue = 10, Step = 0.1, Value = GameSettings.MouseSensitivity, CustomMinimumSize = new Vector2(240, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
			sens.ValueChanged += v =>
			{
				GameSettings.MouseSensitivity = (float)v;
				sensValue.Text = ((float)v).ToString("0.0");
				foreach (var n in GetTree().GetNodesInGroup("head_movement"))
					if (n is HeadMovement3D h) h.MouseSensitivity = (float)v;
			};
			sensRow.AddChild(sens);
			sensRow.AddChild(sensValue);
			column.AddChild(sensRow);

			// statistiques d'utilisation anonymes (mesure d'audience) : le joueur peut les refuser
			var stats = new CheckButton { Text = I18n.T("Envoyer des statistiques d'utilisation anonymes"), ButtonPressed = Telemetry.Enabled };
			stats.Toggled += on => Telemetry.Enabled = on;
			stats.TooltipText = I18n.T("Écrans visités, temps passé, modes joués : aucun compte n'y est relié. Elles servent à améliorer le jeu et sont effacées après 25 mois.");
			column.AddChild(stats);
			column.AddChild(new HSeparator());

			// la liste défile : « Retour » reste visible même dans une petite fenêtre
			var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 80f) };
			var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			list.AddThemeConstantOverride("separation", 6);
			scroll.AddChild(list);
			column.AddChild(scroll);

			foreach (var (action, label) in Rows)
			{
				var row = new HBoxContainer();
				row.AddChild(new Label { Text = I18n.T(label), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
				var button = new Button { CustomMinimumSize = new Vector2(240, 0), Text = CurrentText(action) };
				string a = action;
				button.Pressed += () => BeginRebind(a);
				row.AddChild(button);
				list.AddChild(row);
				_buttons[action] = button;
			}

			RefreshConflicts();

			column.AddChild(new HSeparator());
			var bottom = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			bottom.AddThemeConstantOverride("separation", 12);
			var reset = new Button { Text = I18n.T("Touches par défaut") };
			reset.Pressed += ResetAll;
			var close = new Button { Text = I18n.T("Retour") };
			close.Pressed += Close;
			bottom.AddChild(reset);
			bottom.AddChild(close);
			column.AddChild(bottom);
		}

		private static string CurrentText(string action)
		{
			var events = InputMap.ActionGetEvents(action);
			return events.Count > 0 ? GameSettings.Describe(events[0]) : "—";
		}

		private void BeginRebind(string action)
		{
			if (_waiting != null) _buttons[_waiting].Text = CurrentText(_waiting);
			_waiting = action;
			_buttons[action].Text = I18n.T("Appuie sur une touche… (Échap : annuler, Suppr : aucune)");
		}

		public override void _Input(InputEvent e)
		{
			if (_waiting == null)
			{
				if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) { Close(); GetViewport().SetInputAsHandled(); }
				return;
			}

			InputEvent chosen = null;
			bool clear = false;
			if (e is InputEventKey { Pressed: true, Echo: false } k)
			{
				if (k.Keycode == Key.Escape) { _buttons[_waiting].Text = CurrentText(_waiting); _waiting = null; GetViewport().SetInputAsHandled(); return; }
				if (k.Keycode is Key.Delete or Key.Backspace) clear = true;      // aucune touche pour cette action
				// touche logique (la lettre affichée) ; la rangée de chiffres reste liée à la position physique
				bool digit = _waiting is "weapon_slot_1" or "weapon_slot_2" or "holster";
				if (!clear) chosen = digit ? new InputEventKey { PhysicalKeycode = k.PhysicalKeycode } : new InputEventKey { Keycode = k.Keycode };
			}
			else if (e is InputEventMouseButton { Pressed: true } m)
			{
				// la molette ne fait pas défiler la liste pendant qu'on attend une touche
				GetViewport().SetInputAsHandled();
				if (m.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle or MouseButton.Xbutton1 or MouseButton.Xbutton2)
					chosen = new InputEventMouseButton { ButtonIndex = m.ButtonIndex };
				// un cran de molette : seulement pour les actions à appui simple (changer d'arme, recharger…)
				else if (InputManager.IsWheel(m.ButtonIndex) && Array.IndexOf(InputManager.WheelActions, _waiting) >= 0)
					chosen = new InputEventMouseButton { ButtonIndex = m.ButtonIndex };
				else return;
			}
			if (chosen == null && !clear) return;

			// plusieurs actions peuvent partager une touche : elles sont alors signalées en rouge (voir RefreshConflicts)
			InputMap.ActionEraseEvents(_waiting);
			if (chosen != null) InputMap.ActionAddEvent(_waiting, chosen);
			GameSettings.SetBinding(_waiting, chosen ?? new InputEventKey());
			_waiting = null;
			RefreshConflicts();
			GetViewport().SetInputAsHandled();
		}

		/// <summary>
		/// Deux actions (ou plus) sur la même touche ou le même bouton de souris : leurs cases passent en rouge avec un « ! »,
		/// et l'infobulle dit avec quelle action la touche est partagée.
		/// </summary>
		private void RefreshConflicts()
		{
			var byKey = new Dictionary<string, List<string>>();
			foreach (var (action, _) in Rows)
			{
				var events = InputMap.ActionGetEvents(action);
				if (events.Count == 0) continue;
				string code = GameSettings.Encode(events[0]);
				if (string.IsNullOrEmpty(code) || code is "phys:0" or "key:0") continue;
				if (!byKey.TryGetValue(code, out var list)) byKey[code] = list = new List<string>();
				list.Add(action);
			}
			foreach (var (action, _) in Rows)
			{
				var button = _buttons[action];
				var events = InputMap.ActionGetEvents(action);
				string code = events.Count > 0 ? GameSettings.Encode(events[0]) : "";
				var shared = byKey.TryGetValue(code, out var list) && list.Count > 1 ? list.FindAll(x => x != action) : null;
				if (shared == null)
				{
					button.Text = CurrentText(action);
					button.TooltipText = "";
					foreach (var style in new[] { "normal", "hover", "pressed" }) button.RemoveThemeStyleboxOverride(style);
					button.RemoveThemeColorOverride("font_color");
					continue;
				}
				button.Text = "!  " + CurrentText(action);
				var names = shared.ConvertAll(x => I18n.T(Array.Find(Rows, r => r.Action == x).Label));
				button.TooltipText = I18n.T("Cette touche sert aussi à : {0}", string.Join(", ", names));
				var red = new StyleBoxFlat { BgColor = new Color(0.45f, 0.07f, 0.07f, 0.95f), BorderColor = new Color(1f, 0.3f, 0.3f) };
				red.SetBorderWidthAll(2); red.SetCornerRadiusAll(6); red.SetContentMarginAll(6);
				var redHover = (StyleBoxFlat)red.Duplicate(); redHover.BgColor = new Color(0.58f, 0.1f, 0.1f, 0.95f);
				button.AddThemeStyleboxOverride("normal", red);
				button.AddThemeStyleboxOverride("hover", redHover);
				button.AddThemeStyleboxOverride("pressed", redHover);
				button.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.85f));
			}
		}

		private void ResetAll()
		{
			GameSettings.ResetBindings();
			var input = GetNodeOrNull<InputManager>(GlobalPaths.Managers.INPUT_MANAGER);
			input?.InitializeInputMap();
			_waiting = null;
			RefreshConflicts();
		}

		private void Close()
		{
			Closed?.Invoke();
			QueueFree();
		}
	}
}
