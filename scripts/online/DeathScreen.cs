using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenEsport.Core;
using Openesport.Inventory;
using Openesport.Menus;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Écran de mort et de fin de partie (battle royale), en trois onglets :
	/// « Suivre la partie » (on regarde un coéquipier, l'écran s'efface), « Récapitulatif de mort » (ma carte, celle de mon tueur,
	/// les derniers échanges de dégâts) et « Résumé du match » (les cartes de mon équipe et le bilan de chacun).
	/// </summary>
	public partial class DeathScreen : CanvasLayer
	{
		public enum Tab { Watch, Recap, Summary }

		/// <summary>Quitter la partie ; passer au joueur suivant à regarder.</summary>
		public Action OnLeave, OnNextWatch;

		public Tab Current { get; private set; } = Tab.Recap;

		private Control _root, _veil, _recapPage, _summaryPage, _watchBar;
		private Label _title, _watchName;
		private readonly Dictionary<Tab, Button> _tabs = new();
		private string _recapKey, _summaryKey;

		public DeathScreen() { Layer = 105; }

		public override void _Ready()
		{
			_root = new Control { Theme = MenuStyle.SharedTheme, MouseFilter = Control.MouseFilterEnum.Ignore };
			_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			AddChild(_root);
			_veil = new ColorRect { Color = new Color(0.02f, 0.04f, 0.08f, 0.9f), MouseFilter = Control.MouseFilterEnum.Stop };
			_veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			_root.AddChild(_veil);

			// onglets en haut, au centre ; « Quitter » à droite
			var bar = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			bar.AddThemeConstantOverride("separation", 6);
			bar.AnchorLeft = 0f; bar.AnchorRight = 1f; bar.OffsetTop = 14; bar.OffsetBottom = 62;
			_root.AddChild(bar);
			AddTab(bar, Tab.Watch, I18n.T("SUIVRE LA PARTIE"));
			AddTab(bar, Tab.Recap, I18n.T("RÉCAPITULATIF DE MORT"));
			AddTab(bar, Tab.Summary, I18n.T("RÉSUMÉ DU MATCH"));
			var leave = new Button { Text = I18n.T("Quitter"), CustomMinimumSize = new Vector2(140, 44) };
			leave.SetAnchorsPreset(Control.LayoutPreset.TopRight);
			leave.Position = new Vector2(-160, 16);
			leave.Pressed += () => OnLeave?.Invoke();
			_root.AddChild(leave);

			_title = new Label { Position = new Vector2(40, 76), MouseFilter = Control.MouseFilterEnum.Ignore };
			_title.AddThemeFontSizeOverride("font_size", 30);
			_root.AddChild(_title);

			_recapPage = Page();
			_summaryPage = Page();

			// suivre la partie : un simple bandeau en bas
			_watchBar = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			_watchBar.AnchorLeft = 0f; _watchBar.AnchorRight = 1f; _watchBar.AnchorTop = 1f; _watchBar.AnchorBottom = 1f;
			_watchBar.OffsetTop = -90; _watchBar.OffsetBottom = -40;
			_watchBar.AddThemeConstantOverride("separation", 16);
			_watchName = new Label();
			_watchName.AddThemeFontSizeOverride("font_size", 22);
			_watchBar.AddChild(_watchName);
			var next = new Button { Text = I18n.T("Joueur suivant"), CustomMinimumSize = new Vector2(170, 44) };
			next.Pressed += () => OnNextWatch?.Invoke();
			_watchBar.AddChild(next);
			_root.AddChild(_watchBar);
			Select(Current);
		}

		private Control Page()
		{
			var page = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			page.AnchorRight = 1f; page.AnchorBottom = 1f; page.OffsetTop = 120; page.OffsetLeft = 30; page.OffsetRight = -30; page.OffsetBottom = -20;
			_root.AddChild(page);
			return page;
		}

		private void AddTab(HBoxContainer bar, Tab tab, string text)
		{
			var b = new Button { Text = text, ToggleMode = true, CustomMinimumSize = new Vector2(250, 44) };
			b.Pressed += () => Select(tab);
			bar.AddChild(b);
			_tabs[tab] = b;
		}

		public void Select(Tab tab)
		{
			Current = tab;
			foreach (var kv in _tabs) kv.Value.SetPressedNoSignal(kv.Key == tab);
			if (_root == null) return;
			_veil.Visible = tab != Tab.Watch;
			_recapPage.Visible = tab == Tab.Recap;
			_summaryPage.Visible = tab == Tab.Summary;
			_watchBar.Visible = tab == Tab.Watch;
			_title.Visible = tab != Tab.Watch;
		}

		/// <summary>L'onglet « Suivre » n'a de sens que tant que quelqu'un de vivant peut être regardé.</summary>
		public void SetWatchAvailable(bool available)
		{
			if (_tabs.TryGetValue(Tab.Watch, out var b)) b.Disabled = !available;
			if (!available && Current == Tab.Watch) Select(Tab.Summary);
		}

		public void SetTitle(string text, Color color)
		{
			if (_title == null) return;
			_title.Text = text;
			_title.AddThemeColorOverride("font_color", color);
		}

		public void SetWatching(string name) { if (_watchName != null) _watchName.Text = I18n.T("Tu suis {0}", name); }

		// ------------------------------------------------------------------ récapitulatif de mort

		public void ShowRecap(DeathRecap recap, IReadOnlyList<RosterEntry> roster, ushort me, bool legends)
		{
			if (_recapPage == null) return;
			string key = recap == null ? "-" : recap.Killer + ":" + string.Join(",", recap.Lines.Select(l => $"{l.Other}{l.Weapon}{l.Damage}{l.Received}")) + roster.Count;
			if (key == _recapKey) return;
			_recapKey = key;
			foreach (Node c in _recapPage.GetChildren()) c.QueueFree();
			if (recap == null) return;

			var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			row.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			row.AddThemeConstantOverride("separation", 30);
			_recapPage.AddChild(row);
			var area = _root.GetViewportRect().Size;
			float scale = Mathf.Clamp(Mathf.Min((area.Y - 160f) / PlayerBannerCard.Reference.Y, area.X * 0.27f / PlayerBannerCard.Reference.X), 0.3f, 1.2f);

			row.AddChild(CardColumn(roster.FirstOrDefault(r => r.Id == me), I18n.T("ÉLIMINÉ"), MenuStyle.Cyan, scale, legends));

			// au centre : le coup fatal, puis l'historique
			var mid = new VBoxContainer { CustomMinimumSize = new Vector2(Mathf.Min(520f, area.X * 0.34f), 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
			mid.AddThemeConstantOverride("separation", 6);
			row.AddChild(mid);
			string killerName = NameOf(roster, recap.Killer);
			var fatal = recap.Lines.FirstOrDefault(l => l.Received && l.Other == recap.Killer);
			var head = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			head.AddChild(Text(recap.Killer == 0xFFFF ? I18n.T("MORT DANS LA ZONE") : I18n.T("TUÉ PAR"), 16, MenuStyle.Red));
			var big = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			big.AddThemeConstantOverride("separation", 14);
			if (recap.Killer != 0xFFFF) big.AddChild(Text(fatal.Damage.ToString(), 54, MenuStyle.Red));
			var icon = WeaponIcon(recap.Weapon, 54);
			if (icon != null) big.AddChild(icon);
			big.AddChild(Text(WeaponName(recap.Weapon), 20, MenuStyle.Ink));
			head.AddChild(big);
			if (recap.Killer != 0xFFFF) head.AddChild(Text(I18n.T("en {0} coup(s) par {1}", Math.Max(1, (int)fatal.Hits), killerName), 16, MenuStyle.Muted));
			var headCard = MenuStyle.Card(head, 0, 14);
			mid.AddChild(headCard);
			// à droite : la carte du tueur ; un clic sur une ligne (ou sur le cadre du coup fatal) montre celle de ce joueur
			var other = new HBoxContainer();
			var lines = new List<(ushort Id, Control Line)>();
			void ShowOther(ushort id)
			{
				foreach (Node c in other.GetChildren()) c.QueueFree();
				foreach (var (lid, ctl) in lines) ctl.SelfModulate = lid == id ? new Color(1f, 1f, 1f, 1f) : new Color(1f, 1f, 1f, 0f);
				if (id == 0xFFFF || !roster.Any(r => r.Id == id)) return;
				bool killer = id == recap.Killer;
				other.AddChild(CardColumn(roster.First(r => r.Id == id), killer ? I18n.T("TUEUR") : I18n.T("ADVERSAIRE"), killer ? MenuStyle.Red : MenuStyle.Cyan, scale, legends));
			}
			Clickable(headCard, () => ShowOther(recap.Killer));
			foreach (var l in recap.Lines)
			{
				var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
				line.AddThemeConstantOverride("separation", 10);
				var color = l.Received ? MenuStyle.Red : MenuStyle.Ink;
				line.AddChild(Text(l.Damage.ToString(), 22, color, 64));
				var wi = WeaponIcon(l.Weapon, 26);
				if (wi != null) line.AddChild(wi);
				string who = NameOf(roster, l.Other);
				line.AddChild(Text(l.Received ? I18n.T("par {0}", who) : I18n.T("à {0}", who), 16, l.Received ? color : MenuStyle.Muted));
				if (l.Hits > 1) line.AddChild(Text(I18n.T("({0} coups)", l.Hits), 14, MenuStyle.Muted));
				var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand, SelfModulate = new Color(1f, 1f, 1f, 0f) };
				var sel = new StyleBoxFlat { BgColor = new Color(1f, 1f, 1f, 0.08f), BorderColor = new Color(1f, 1f, 1f, 0.25f), ContentMarginLeft = 6, ContentMarginRight = 6 };
				sel.SetBorderWidthAll(1); sel.SetCornerRadiusAll(6);
				box.AddThemeStyleboxOverride("panel", sel);
				box.AddChild(line);
				ushort id = l.Other;
				Clickable(box, () => ShowOther(id));
				lines.Add((id, box));
				mid.AddChild(box);
			}
			row.AddChild(other);
			ShowOther(recap.Killer);
		}

		/// <summary>Clic gauche sur <paramref name="c"/> : <paramref name="action"/>.</summary>
		private static void Clickable(Control c, Action action)
		{
			c.MouseFilter = Control.MouseFilterEnum.Stop;
			c.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
			c.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) action(); };
		}

		// ------------------------------------------------------------------ résumé du match

		public void ShowSummary(TeamSummary summary, IReadOnlyList<RosterEntry> roster, bool legends)
		{
			if (_summaryPage == null) return;
			string key = summary == null ? "-" : summary.Placement + ":" + string.Join(",", summary.Members.Select(m => $"{m.Id}/{m.Kills}/{m.Assists}/{m.Knocks}/{m.Damage}/{m.Seconds}/{m.Revives}")) + roster.Count;
			if (key == _summaryKey) return;
			_summaryKey = key;
			foreach (Node c in _summaryPage.GetChildren()) c.QueueFree();
			if (summary == null) return;

			var page = new VBoxContainer();
			page.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			page.AddThemeConstantOverride("separation", 12);
			_summaryPage.AddChild(page);
			int teamKills = summary.Members.Sum(m => m.Kills);
			var header = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			header.AddThemeConstantOverride("separation", 40);
			if (summary.Placement > 0) header.AddChild(Text(I18n.T("CLASSEMENT DE L'ÉQUIPE  #{0}", summary.Placement), 26, new Color("ffd166")));
			header.AddChild(Text(I18n.T("ÉLIMINATIONS DE L'ÉQUIPE  {0}", teamKills), 26, MenuStyle.Ink));
			page.AddChild(header);

			// les bannières portent éliminations, assistances et dégâts ; en dessous, une ligne courte pour le reste. Tout tient à l'écran.
			var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
			row.AddThemeConstantOverride("separation", 20);
			page.AddChild(row);
			var area = _root.GetViewportRect().Size;
			int n = Math.Max(1, summary.Members.Count);
			float scale = Mathf.Clamp(Mathf.Min((area.Y - 330f) / PlayerBannerCard.Reference.Y, (area.X - 80f) / n / (PlayerBannerCard.Reference.X + 20f)), 0.2f, 1f);
			foreach (var m in summary.Members)
			{
				var col = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
				col.AddThemeConstantOverride("separation", 4);
				var entry = roster.FirstOrDefault(r => r.Id == m.Id);
				var holder = new Control { CustomMinimumSize = PlayerBannerCard.Reference * scale, MouseFilter = Control.MouseFilterEnum.Ignore };
				if (entry.Name != null) holder.AddChild(new PlayerBannerCard(entry, GameMode.BattleRoyale, legends) { Scale = new Vector2(scale, scale), MatchStats = (m.Kills, m.Assists, m.Damage) });
				col.AddChild(holder);
				var stats = new VBoxContainer();
				stats.AddThemeConstantOverride("separation", 0);
				stats.AddChild(Stat(I18n.T("Mises à terre"), m.Knocks.ToString()));
				stats.AddChild(Stat(I18n.T("Temps de survie"), $"{m.Seconds / 60}:{m.Seconds % 60:00}"));
				stats.AddChild(Stat(I18n.T("Réanimations"), m.Revives.ToString()));
				col.AddChild(MenuStyle.Card(stats, PlayerBannerCard.Reference.X * scale, 8));
				row.AddChild(col);
			}
		}

		// ------------------------------------------------------------------ petits éléments

		private static Control CardColumn(RosterEntry entry, string label, Color color, float scale, bool legends)
		{
			var col = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
			col.AddThemeConstantOverride("separation", 8);
			col.AddChild(Text(label, 20, color));
			var holder = new Control { CustomMinimumSize = PlayerBannerCard.Reference * scale, MouseFilter = Control.MouseFilterEnum.Ignore };
			if (entry.Name != null) holder.AddChild(new PlayerBannerCard(entry, GameMode.BattleRoyale, legends) { Scale = new Vector2(scale, scale) });
			col.AddChild(holder);
			return col;
		}

		private static Control Stat(string name, string value)
		{
			var h = new HBoxContainer();
			var l = Text(name, 15, MenuStyle.Muted);
			l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
			h.AddChild(l);
			h.AddChild(Text(value, 17, MenuStyle.Ink));
			return h;
		}

		private static Label Text(string text, int size, Color color, float minWidth = 0f)
		{
			var l = new Label { Text = text, CustomMinimumSize = new Vector2(minWidth, 0), VerticalAlignment = VerticalAlignment.Center };
			l.AddThemeFontSizeOverride("font_size", size);
			l.AddThemeColorOverride("font_color", color);
			return l;
		}

		private static string NameOf(IReadOnlyList<RosterEntry> roster, ushort id)
		{
			foreach (var r in roster) if (r.Id == id) return r.Name;
			return "?";
		}

		public static string WeaponName(byte weapon) => weapon switch
		{
			0 => I18n.T("poings"),
			250 => I18n.T("zone"),
			251 => I18n.T("chute"),
			_ => ItemDatabase.Get(ItemDefs.Get(weapon)?.Name)?.DisplayName ?? ItemDefs.Get(weapon)?.Name ?? "?",
		};

		private static TextureRect WeaponIcon(byte weapon, float height)
		{
			var tex = ItemIcons.Get(ItemDefs.Get(weapon)?.Name);
			if (tex == null) return null;
			return new TextureRect { Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				CustomMinimumSize = new Vector2(height * 2f, height), MouseFilter = Control.MouseFilterEnum.Ignore };
		}
	}
}
