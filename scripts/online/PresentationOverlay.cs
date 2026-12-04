using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenEsport.Core;
using Openesport.Menus;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Présentation juste avant le départ (<see cref="MatchPhase.Presenting"/>) : d'abord les cartes joueur de son équipe (seul : sa carte),
	/// puis l'équipe championne, celle du joueur au meilleur dernier résultat (seul : ce joueur), sa carte bordée d'or. Le serveur décide de tout ;
	/// l'écran n'affiche que la liste des joueurs et l'état de la partie qu'il envoie.
	/// </summary>
	public partial class PresentationOverlay : CanvasLayer
	{
		private Control _root;
		private Label _title, _subtitle, _timer;
		private HBoxContainer _row;
		private string _shownKey;

		public PresentationOverlay() { Layer = 110; }

		public override void _Ready()
		{
			_root = new Control { Theme = MenuStyle.SharedTheme, MouseFilter = Control.MouseFilterEnum.Ignore };
			_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			AddChild(_root);
			_root.AddChild(MenuStyle.Backdrop());

			_title = new Label { Position = new Vector2(40, 24), MouseFilter = Control.MouseFilterEnum.Ignore };
			_title.AddThemeFontSizeOverride("font_size", 40);
			_root.AddChild(_title);
			_subtitle = new Label { Position = new Vector2(42, 78), MouseFilter = Control.MouseFilterEnum.Ignore };
			_subtitle.AddThemeFontSizeOverride("font_size", 20);
			_subtitle.Modulate = new Color(1, 1, 1, 0.8f);
			_root.AddChild(_subtitle);
			_timer = new Label { HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = Control.MouseFilterEnum.Ignore };
			_timer.AddThemeFontSizeOverride("font_size", 96);
			_timer.AddThemeColorOverride("font_color", new Color("ffd166"));
			_timer.SetAnchorsPreset(Control.LayoutPreset.TopRight);
			_timer.Position = new Vector2(-260, 8); _timer.Size = new Vector2(220, 120);
			_root.AddChild(_timer);

			_row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
			_row.AddThemeConstantOverride("separation", 0);
			_row.AnchorLeft = 0.03f; _row.AnchorRight = 0.97f; _row.AnchorTop = 0.17f; _row.AnchorBottom = 0.96f;
			_root.AddChild(_row);
		}

		/// <summary>Met l'écran à jour : liste des joueurs, mon équipe, état de la partie (étape, équipe championne, secondes restantes).</summary>
		public void Refresh(IReadOnlyList<RosterEntry> roster, ushort me, byte myTeam, MatchStatus m, GameMode mode)
		{
			if (_row == null) return;
			bool champion = m.ChampionStage && m.ChampionTeam != 255;
			byte team = champion ? m.ChampionTeam : myTeam;
			var members = roster.Where(r => r.Team == team).OrderByDescending(r => champion ? r.Id == m.ChampionPlayer : r.Id == me).ThenBy(r => r.Id).ToList();
			if (members.Count == 0) members = roster.Where(r => r.Id == me).ToList();
			bool solo = members.Count <= 1;
			bool legends = roster.Any(r => r.Legend != 0);

			// secondes restantes de l'étape en cours : la partie démarre à la fin de la seconde
			_timer.Text = m.Countdown > 0 ? m.Countdown.ToString() : "";
			if (champion)
			{
				_title.Text = solo ? I18n.T("Champion") : I18n.T("Équipe championne");
				var best = roster.FirstOrDefault(r => r.Id == m.ChampionPlayer);
				_subtitle.Text = best.Name != null ? I18n.T("Meilleur dernier résultat : {0}", best.Name) : "";
			}
			else
			{
				_title.Text = solo ? I18n.T("Ta carte") : I18n.T("Ton équipe");
				_subtitle.Text = I18n.T("La partie va commencer");
			}

			string key = (champion ? "c" : "t") + string.Join(",", members.Select(r => $"{r.Id}:{r.Legend}:{r.AccountId}"));
			if (key == _shownKey) return;
			_shownKey = key;
			foreach (Node c in _row.GetChildren()) c.QueueFree();
			// cartes à la plus grande taille qui tient dans la rangée
			var area = _root.GetViewportRect().Size * new Vector2(0.94f, 0.80f);
			int n = Mathf.Max(1, members.Count);
			float scale = Mathf.Min(area.Y / PlayerBannerCard.Reference.Y, area.X / n / PlayerBannerCard.Reference.X);
			scale = Mathf.Clamp(scale, 0.3f, 1.4f);
			foreach (var r in members)
			{
				var holder = new Control { CustomMinimumSize = PlayerBannerCard.Reference * scale, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
				var card = new PlayerBannerCard(r, mode, legends, champion && r.Id == m.ChampionPlayer) { Scale = new Vector2(scale, scale) };
				holder.AddChild(card);
				_row.AddChild(holder);
			}
		}
	}
}
