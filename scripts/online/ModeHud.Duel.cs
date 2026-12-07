using Openesport.Utils;
using System;
using Godot;
using OpenEsport.Core;
using Openesport.Inventory;

namespace Openesport.Online
{
	/// <summary>Interface du 1 VS 1 : score des manches, équipement de la manche, annonces, et écran de choix de l'équipement (règle « choisi au début »).</summary>
	public partial class ModeHud
	{
		private ModeState _duelPrev;
		private bool _duelPrevKnown;

		private static string Me => $"[color=#{Hex(Blue)}]{I18n.T("Toi")}[/color]";
		private static string Them => $"[color=#{Hex(Red)}]{I18n.T("Adversaire")}[/color]";

		/// <summary>Lignes du haut : manche et score (moi à gauche, l'adversaire à droite), puis l'état de la manche.</summary>
		private (string l1, string l2) DuelLines(ModeState m, string timer)
		{
			int mine = m.MySide == 0 ? m.Score0 : m.Score1, theirs = m.MySide == 0 ? m.Score1 : m.Score0;
			string l1 = (m.Round > 0 ? I18n.T("Manche {0}", m.Round) + "   ·   " : "") + $"{Me} [b]{mine}[/b]  —  [b]{theirs}[/b] {Them}   " + I18n.T("(premier à {0})", m.Target);
			string l2 = (DuelStage)m.Stage switch
			{
				DuelStage.Pick => I18n.T("[color=#ffd23f]Choix de l'équipement[/color]   ·   {0}", timer),
				DuelStage.Prepare => I18n.T("[color=#ffd23f]Prépare-toi…[/color]   {0}", timer),
				DuelStage.Round => timer,
				_ => m.RoundWinner == 255 ? I18n.T("Manche nulle : elle est rejouée") : m.RoundWinner == m.MySide ? I18n.T("[color=#6fe08a]Manche gagnée[/color]") : I18n.T("[color=#ff6152]Manche perdue[/color]"),
			};
			return (l1, l2);
		}

		/// <summary>Menu de choix ouvert tout seul pendant l'étape de choix (tant que je n'ai pas validé), et annonces des manches.</summary>
		private void UpdateDuel(ModeState m, MatchPhase phase)
		{
			bool picking = !Spectator && phase == MatchPhase.Playing && m.DuelPolicy == DuelPolicy.Choice && (DuelStage)m.Stage == DuelStage.Pick && !m.Picked;
			if (picking && !(MenuOpen && _menuKind == "duel")) ToggleMenu("duel");
			else if (!picking && MenuOpen && _menuKind == "duel") CloseMenu();
			else if (picking && m.Loadout.Pack() != _duelPrev.Loadout.Pack()) Rebuild();
			// le temps restant change chaque seconde : on ne met à jour que son texte (reconstruire fermerait l'infobulle survolée)
			else if (picking && m.TimeLeft != _duelPrev.TimeLeft && _duelInfo != null && GodotObject.IsInstanceValid(_duelInfo)) _duelInfo.Text = DuelInfoText(m.TimeLeft);

			var p = _duelPrev;
			bool known = _duelPrevKnown;
			_duelPrev = m; _duelPrevKnown = phase == MatchPhase.Playing;
			if (!known || phase != MatchPhase.Playing) return;
			var stage = (DuelStage)m.Stage;
			if (stage == DuelStage.Prepare && (m.Round != p.Round || (DuelStage)p.Stage != DuelStage.Prepare))
				Announce(I18n.T("[b]MANCHE {0}[/b]", m.Round), Gold, 2f, true);
			else if (stage == DuelStage.Round && (DuelStage)p.Stage == DuelStage.Prepare)
				Announce(I18n.T("[b]COMBATTEZ ![/b]"), Green, 1.5f, true);
			else if (stage == DuelStage.RoundEnd && (DuelStage)p.Stage != DuelStage.RoundEnd)
				Announce(m.RoundWinner == 255 ? I18n.T("[b]MANCHE NULLE[/b]") : m.RoundWinner == m.MySide ? I18n.T("[b]MANCHE GAGNÉE[/b]") : I18n.T("[b]MANCHE PERDUE[/b]"),
					m.RoundWinner == 255 ? Gold : m.RoundWinner == m.MySide ? Green : Red, 2.5f, true);
		}

		/// <summary>
		/// Écran de choix : une ligne par catégorie (arme, viseur, grenade, soin) avec son nom à gauche, l'option retenue cochée, puis « Valider ».
		/// Compact : il tient en entier dans l'écran (1152 × 648 de référence), bouton « Valider » compris ; au besoin, la liste défile.
		/// </summary>
		private void BuildDuelPick()
		{
			var l = _last.Loadout;
			var title = new Label { Text = I18n.T("Choisis ton équipement"), HorizontalAlignment = HorizontalAlignment.Center };
			title.AddThemeFontSizeOverride("font_size", 22);
			_menuBox.AddChild(title);
			var info = _duelInfo = new Label { Text = DuelInfoText(_last.TimeLeft), AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center };
			info.AddThemeColorOverride("font_color", new Color(0.7f, 0.73f, 0.78f));
			info.AddThemeFontSizeOverride("font_size", 14);
			_menuBox.AddChild(info);
			var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
			var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			rows.AddThemeConstantOverride("separation", 6);
			scroll.AddChild(rows);
			_menuBox.AddChild(scroll);
			Row(rows, I18n.T("ARME 1"), DuelRules.Weapons, l.Weapon, 0);
			Row(rows, I18n.T("VISEUR DE L'ARME 1"), DuelRules.Optics, l.Optic, 1);
			Row(rows, I18n.T("ARME 2"), DuelRules.Weapons, l.Weapon2, 4);
			Row(rows, I18n.T("VISEUR DE L'ARME 2"), DuelRules.Optics, l.Optic2, 5);
			Row(rows, I18n.T("GRENADE"), DuelRules.Grenades, l.Grenade, 2);
			Row(rows, I18n.T("SOIN"), DuelRules.Heals, l.Heal, 3);
			var ok = new Button { Text = I18n.T("Valider"), CustomMinimumSize = new Vector2(0, 42) };
			ok.AddThemeFontSizeOverride("font_size", 19);
			ok.Pressed += () => { Send?.Invoke(CommandType.DuelPick, DuelRules.ConfirmPick); _last.Picked = true; CloseMenu(); };
			_menuBox.AddChild(ok);
		}

		private Label _duelInfo;

		private static string DuelInfoText(int seconds) => I18n.T("Tu le gardes pour toute la partie. Sans validation à temps, un équipement est tiré au hasard ({0} s).", seconds)
			+ "  " + I18n.T("Survole une image pour voir son nom et ses caractéristiques.");

		/// <summary>Infobulle d'un choix : son nom et, pour une arme, ses caractéristiques (dégâts par balle, cadence, munitions, chargeur, rechargement, portée).</summary>
		private static string ChoiceTooltip(DuelChoice c)
		{
			string name = I18n.T(c.Label);
			if (c.Item == ItemIds.None || WeaponDefs.Get(c.Item) == null) return name;
			var w = WeaponDefs.Get(c.Item);
			string ammo = "";
			foreach (var d in ItemDefs.All) if (d.Kind == ItemKind.Ammo && d.AmmoType == w.AmmoType) { ammo = ItemDatabase.Get(d.Name)?.DisplayName ?? d.Name; break; }
			string damage = w.Pellets > 1 ? $"{w.Pellets} × {w.Damage:0}" : $"{w.Damage:0}";
			const string nl = "\n";
			return name
				+ nl + I18n.T("Dégâts par balle : {0}", damage)
				+ nl + I18n.T("Cadence : {0} coups/min ({1})", Mathf.RoundToInt(w.RoundsPerMinute), w.Automatic ? I18n.T("automatique") : I18n.T("coup par coup"))
				+ (ammo.Length > 0 ? nl + I18n.T("Munitions : {0}", ammo) : "")
				+ nl + I18n.T("Chargeur : {0}", w.MagazineSize)
				+ nl + I18n.T("Rechargement : {0} s", w.ReloadSeconds.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture))
				+ nl + I18n.T("Portée : {0} m", Mathf.RoundToInt(w.Range));
		}

		/// <summary>Image de l'objet d'un choix (null pour « sans viseur », « sans grenade »).</summary>
		private static Texture2D ChoiceIcon(DuelChoice c)
		{
			if (c.Item == ItemIds.None) return null;
			var def = ItemDatabase.Get(ItemDefs.Get(c.Item)?.Name);
			if (def == null) return null;
			return def.Type == ItemType.Consumable && !string.IsNullOrEmpty(def.IconPath) && ResourceLoader.Exists(def.IconPath) ? GD.Load<Texture2D>(def.IconPath) : ItemIcons.Get(def.Id);
		}

		/// <summary>Une catégorie : son nom, puis une case par option avec l'image de l'objet (nom et caractéristiques au survol) ; la case retenue est encadrée.</summary>
		private void Row(VBoxContainer rows, string name, DuelChoice[] list, int selected, int category)
		{
			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 10);
			var label = new Label { Text = name, CustomMinimumSize = new Vector2(150, 0), AutowrapMode = TextServer.AutowrapMode.WordSmart, VerticalAlignment = VerticalAlignment.Center };
			label.AddThemeFontSizeOverride("font_size", 13);
			label.AddThemeColorOverride("font_color", new Color(0.7f, 0.73f, 0.78f));
			row.AddChild(label);
			var flow = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			flow.AddThemeConstantOverride("h_separation", 5);
			flow.AddThemeConstantOverride("v_separation", 5);
			for (int i = 0; i < list.Length; i++)
			{
				int index = i;
				var icon = ChoiceIcon(list[i]);
				var b = new Button
				{
					ToggleMode = true, ButtonPressed = i == selected, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(84, 60),
					TooltipText = ChoiceTooltip(list[i]), Icon = icon, ExpandIcon = true, IconAlignment = HorizontalAlignment.Center, VerticalIconAlignment = VerticalAlignment.Center,
					Text = icon == null ? "—" : "",
				};
				b.AddThemeFontSizeOverride("font_size", 22);
				if (i == selected)
				{
					var box = new StyleBoxFlat { BgColor = new Color(0.16f, 0.2f, 0.12f, 0.95f), BorderColor = Gold, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6 };
					box.SetBorderWidthAll(3);
					box.SetContentMarginAll(6);
					foreach (var st in new[] { "normal", "pressed", "hover", "hover_pressed" }) b.AddThemeStyleboxOverride(st, box);
				}
				// soins en plusieurs exemplaires : le nombre dans le coin
				if (list[i].Count > 1 && icon != null)
				{
					var count = new Label { Text = "x" + list[i].Count, MouseFilter = Control.MouseFilterEnum.Ignore };
					count.AddThemeFontSizeOverride("font_size", 13);
					count.AddThemeConstantOverride("outline_size", 4);
					count.AddThemeColorOverride("font_outline_color", Colors.Black);
					count.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
					count.GrowHorizontal = Control.GrowDirection.Begin; count.GrowVertical = Control.GrowDirection.Begin;
					count.OffsetRight = -4; count.OffsetBottom = -2;
					b.AddChild(count);
				}
				b.Pressed += () => { Send?.Invoke(CommandType.DuelPick, DuelRules.PickArg(category, index)); };
				flow.AddChild(b);
			}
			row.AddChild(flow);
			rows.AddChild(row);
		}
	}
}
