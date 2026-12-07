#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenEsport.Core;

namespace Openesport.EditorTools
{
	/// <summary>
	/// Onglet « Progression » : l'XP que rapporte une partie, la courbe des niveaux (un niveau général et un par mode × classique / légendes),
	/// et les succès (créer, modifier, dupliquer, supprimer). Enregistré dans netcode/OpenEsport.Accounts/progression.json :
	/// le service de comptes le relit dès qu'il change (en ligne : commit, push, git pull puis docker compose build / up -d).
	/// </summary>
	[Tool]
	public partial class ProgressionTab : VBoxContainer
	{
		private static string FilePath => ProjectSettings.GlobalizePath("res://netcode/OpenEsport.Accounts/progression.json");

		private static readonly (string key, string label)[] GoalLabels =
		{
			(ProgressionConfig.GoalPlayed, "Parties jouées"), (ProgressionConfig.GoalWon, "Parties gagnées"), (ProgressionConfig.GoalKills, "Éliminations"),
			(ProgressionConfig.GoalMatchKills, "Éliminations en une partie"), (ProgressionConfig.GoalMatchDamage, "Dégâts en une partie"),
		};
		private static readonly (string key, string label)[] StyleLabels =
		{
			(ProgressionConfig.AnyStyle, "Classique et légendes"), (ProgressionConfig.Classic, "Classique"), (ProgressionConfig.Legends, "Légendes"),
		};

		private ProgressionConfig _config = new ProgressionConfig();
		private SpinBox _xpMatch, _xpWin, _xpTop5, _xpKill, _xpDamage, _xpMinute, _first, _step, _plateau, _max;
		private Label _curve, _status;
		private LineEdit _filter;
		private ItemList _list;
		private readonly List<AchievementDef> _shown = new List<AchievementDef>();
		private AchievementDef _current;
		private bool _filling;
		// fiche du succès
		private VBoxContainer _form;
		private LineEdit _id, _name;
		private TextEdit _description;
		private OptionButton _mode, _style, _goal;
		private SpinBox _count, _xp;
		private CheckBox _enabled, _hidden;

		public override void _Ready()
		{
			SizeFlagsVertical = SizeFlags.ExpandFill;
			AddThemeConstantOverride("separation", 8);
			AddChild(new Label { Text = "Niveaux : un niveau général et un par mode et façon de jouer (classique / légendes). Chaque partie donne de l'XP à sa piste et au niveau général ; un succès débloqué y ajoute la sienne.", AutowrapMode = TextServer.AutowrapMode.WordSmart });
			AddChild(new Label { Text = "Fichier : netcode/OpenEsport.Accounts/progression.json — relu par le service de comptes dès qu'il change (en ligne : commit, push, git pull puis docker compose build et up -d).", AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(0.75f, 0.8f, 0.9f) });

			var actions = new HBoxContainer();
			actions.AddThemeConstantOverride("separation", 8);
			var save = new Button { Text = "Enregistrer" };
			save.Pressed += Save;
			actions.AddChild(save);
			var reload = new Button { Text = "Recharger le fichier" };
			reload.Pressed += Load;
			actions.AddChild(reload);
			var basics = new Button { Text = "Ajouter les succès de base manquants", TooltipText = "Une partie jouée et une partie gagnée pour chaque mode, en classique et avec légendes (28 succès)." };
			basics.Pressed += AddBasics;
			actions.AddChild(basics);
			_status = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			actions.AddChild(_status);
			AddChild(actions);

			// XP par partie et courbe des niveaux
			var rules = new HBoxContainer();
			rules.AddThemeConstantOverride("separation", 6);
			rules.AddChild(Bold("XP d'une partie :"));
			_xpMatch = Spin(rules, "terminée", 0, 100000);
			_xpWin = Spin(rules, "victoire +", 0, 100000);
			_xpTop5 = Spin(rules, "top 5 BR +", 0, 100000);
			_xpKill = Spin(rules, "élimination +", 0, 10000);
			_xpDamage = Spin(rules, "par 100 dégâts +", 0, 10000);
			_xpMinute = Spin(rules, "par minute +", 0, 10000);
			AddChild(rules);
			var levels = new HBoxContainer();
			levels.AddThemeConstantOverride("separation", 6);
			levels.AddChild(Bold("Niveaux :"));
			_first = Spin(levels, "XP du niveau 1 au 2", 1, 10000000);
			_step = Spin(levels, "puis + par niveau", 0, 1000000);
			_plateau = Spin(levels, "jusqu'au niveau (puis coût fixe, 0 = jamais)", 0, 1000000);
			_max = Spin(levels, "niveau maximum (0 = sans limite)", 0, 1000000);
			AddChild(levels);
			_curve = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(0.8f, 0.85f, 0.95f) };
			AddChild(_curve);
			foreach (var s in new[] { _xpMatch, _xpWin, _xpTop5, _xpKill, _xpDamage, _xpMinute, _first, _step, _plateau, _max }) s.ValueChanged += _ => ReadRules();

			AddChild(new HSeparator());

			// succès : la liste à gauche, la fiche à droite
			var split = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
			AddChild(split);
			var left = new VBoxContainer { CustomMinimumSize = new Vector2(320, 0) };
			split.AddChild(left);
			var head = new HBoxContainer();
			head.AddChild(Bold("Succès"));
			_filter = new LineEdit { PlaceholderText = "Filtrer (nom, identifiant, mode…)", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true };
			_filter.TextChanged += _ => RefreshList();
			head.AddChild(_filter);
			left.AddChild(head);
			_list = new ItemList { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 260) };
			_list.ItemSelected += i => Select(i >= 0 && i < _shown.Count ? _shown[(int)i] : null);
			left.AddChild(_list);
			var listActions = new HBoxContainer();
			var add = new Button { Text = "Nouveau" };
			add.Pressed += () => AddNew(new AchievementDef { Id = UniqueId("succes"), Name = "Nouveau succès" });
			listActions.AddChild(add);
			var dup = new Button { Text = "Dupliquer" };
			dup.Pressed += () => { if (_current != null) AddNew(Copy(_current, UniqueId(_current.Id + "_copie"))); };
			listActions.AddChild(dup);
			var del = new Button { Text = "Supprimer" };
			del.Pressed += Delete;
			listActions.AddChild(del);
			left.AddChild(listActions);

			var right = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
			split.AddChild(right);
			_form = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			_form.AddThemeConstantOverride("separation", 6);
			right.AddChild(_form);
			_id = Field<LineEdit>("Identifiant (unique, ne pas changer une fois en ligne : les joueurs l'ont débloqué sous ce nom)", new LineEdit());
			_name = Field<LineEdit>("Nom", new LineEdit());
			_description = Field<TextEdit>("Description", new TextEdit { CustomMinimumSize = new Vector2(0, 60), WrapMode = TextEdit.LineWrappingMode.Boundary });
			_mode = Field<OptionButton>("Mode", new OptionButton());
			_mode.AddItem("Tous les modes");
			foreach (var m in Modes.All) _mode.AddItem(m.Label);
			_style = Field<OptionButton>("Façon de jouer", new OptionButton());
			foreach (var s in StyleLabels) _style.AddItem(s.label);
			_goal = Field<OptionButton>("Objectif (cumulé sur les parties de ce mode et de cette façon de jouer)", new OptionButton());
			foreach (var g in GoalLabels) _goal.AddItem(g.label);
			_count = Field<SpinBox>("Nombre à atteindre", new SpinBox { MinValue = 1, MaxValue = 1000000 });
			_xp = Field<SpinBox>("XP donnée au déblocage", new SpinBox { MinValue = 0, MaxValue = 1000000 });
			_enabled = new CheckBox { Text = "Activé (désactivé : ne se débloque plus, ceux déjà débloqués restent)" };
			_form.AddChild(_enabled);
			_hidden = new CheckBox { Text = "Caché (montré aux joueurs seulement une fois débloqué)" };
			_form.AddChild(_hidden);
			_id.TextChanged += _ => WriteForm();
			_name.TextChanged += _ => WriteForm();
			_description.TextChanged += WriteForm;
			_mode.ItemSelected += _ => WriteForm();
			_style.ItemSelected += _ => WriteForm();
			_goal.ItemSelected += _ => WriteForm();
			_count.ValueChanged += _ => WriteForm();
			_xp.ValueChanged += _ => WriteForm();
			_enabled.Toggled += _ => WriteForm();
			_hidden.Toggled += _ => WriteForm();

			Load();
		}

		private static Label Bold(string text) { var l = new Label { Text = text }; l.AddThemeFontSizeOverride("font_size", 15); return l; }

		private static SpinBox Spin(HBoxContainer row, string label, double min, double max)
		{
			row.AddChild(new Label { Text = label });
			var s = new SpinBox { MinValue = min, MaxValue = max, Step = 1, CustomMinimumSize = new Vector2(96, 0) };
			row.AddChild(s);
			return s;
		}

		private T Field<T>(string label, T control) where T : Control
		{
			_form.AddChild(new Label { Text = label, AutowrapMode = TextServer.AutowrapMode.WordSmart });
			control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			_form.AddChild(control);
			return control;
		}

		// ------------------------------------------------------------------ fichier

		private void Load()
		{
			_config = ProgressionConfig.Load(FilePath);
			_filling = true;
			_xpMatch.Value = _config.Xp.Match; _xpWin.Value = _config.Xp.Win; _xpTop5.Value = _config.Xp.Top5; _xpKill.Value = _config.Xp.Kill; _xpDamage.Value = _config.Xp.Damage; _xpMinute.Value = _config.Xp.PerMinute;
			_first.Value = _config.Levels.First; _step.Value = _config.Levels.Step; _plateau.Value = _config.Levels.Plateau; _max.Value = _config.Levels.Max;
			_filling = false;
			UpdateCurve();
			_current = null;
			RefreshList();
			Select(_config.Achievements.FirstOrDefault());
			SetStatus($"{_config.Achievements.Count} succès chargé(s).", false);
		}

		private void Save()
		{
			var errors = _config.Validate();
			if (errors.Count > 0) { SetStatus("Pas enregistré : " + string.Join(" · ", errors.Take(4)) + (errors.Count > 4 ? $" (+{errors.Count - 4})" : ""), true); return; }
			try
			{
				_config.Save(FilePath);
				SetStatus($"Enregistré : {_config.Achievements.Count} succès ({DateTime.Now:HH:mm:ss}).", false);
			}
			catch (Exception e) { SetStatus("Erreur d'écriture : " + e.Message, true); }
		}

		private void SetStatus(string text, bool error)
		{
			_status.Text = text;
			_status.Modulate = error ? new Color(1f, 0.5f, 0.45f) : new Color(0.6f, 0.95f, 0.65f);
		}

		private void ReadRules()
		{
			if (_filling) return;
			_config.Xp.Match = (int)_xpMatch.Value; _config.Xp.Win = (int)_xpWin.Value; _config.Xp.Top5 = (int)_xpTop5.Value; _config.Xp.Kill = (int)_xpKill.Value; _config.Xp.Damage = (int)_xpDamage.Value; _config.Xp.PerMinute = (int)_xpMinute.Value;
			_config.Levels.First = (int)_first.Value; _config.Levels.Step = (int)_step.Value; _config.Levels.Plateau = (int)_plateau.Value; _config.Levels.Max = (int)_max.Value;
			UpdateCurve();
			SetStatus("Modifié (pas encore enregistré).", false);
		}

		/// <summary>
		/// Aperçu sur 5 000 h, parties de 10 min : joueur moyen (1 élimination, 200 dégâts, 1 victoire sur 5) et très bon joueur
		/// (7 éliminations, 1 400 dégâts, 3 victoires sur 5) ; puis le temps qu'il faut au joueur moyen pour quelques niveaux.
		/// </summary>
		private void UpdateCurve()
		{
			var c = _config.Levels;
			double average = _config.MatchXp(false, 1, 600, 200) * 0.8 + _config.MatchXp(true, 1, 600, 200) * 0.2;
			double strong = _config.MatchXp(false, 7, 600, 1400) * 0.4 + _config.MatchXp(true, 7, 600, 1400) * 0.6;
			const long matches = 5000 * 6;
			int avgLevel = c.Of((long)(average * matches)).level, strongLevel = c.Of((long)(strong * matches)).level;
			double hoursPerXp = 10.0 / 60.0 / Math.Max(1, average);
			var parts = new[] { 10, 100, 500, 1000, 2000 }.Where(l => c.Max <= 0 || l <= c.Max).Select(l => $"niveau {l} : ~{c.Total(l) * hoursPerXp:N0} h");
			_curve.Text = $"En 5 000 h (parties de 10 min) : joueur moyen ≈ {average:N0} XP par partie → niveau {avgLevel:N0} ; très bon joueur ≈ {strong:N0} XP par partie → niveau {strongLevel:N0} (×{strongLevel / (double)Math.Max(1, avgLevel):0.0})."
				+ "\nJoueur moyen : " + string.Join("  ·  ", parts) + $"   —   au palier, un niveau coûte {c.ToNext(Math.Max(1, c.Plateau)):N0} XP.";
		}

		// ------------------------------------------------------------------ liste des succès

		private static string ItemText(AchievementDef a)
		{
			string mode = a.Mode == ProgressionConfig.AnyMode ? "tous modes" : Modes.All.FirstOrDefault(m => m.Key == a.Mode)?.Label ?? a.Mode;
			string style = a.Style == ProgressionConfig.Legends ? "légendes" : a.Style == ProgressionConfig.Classic ? "classique" : "toutes façons";
			return (a.Enabled ? "" : "[désactivé] ") + (a.Hidden ? "[caché] " : "") + a.Name + $"   ({mode}, {style})";
		}

		private void RefreshList()
		{
			string f = _filter?.Text?.Trim().ToLowerInvariant() ?? "";
			_list.Clear();
			_shown.Clear();
			foreach (var a in _config.Achievements)
			{
				string text = ItemText(a);
				if (f.Length > 0 && !(text.ToLowerInvariant().Contains(f) || a.Id.ToLowerInvariant().Contains(f) || (a.Description ?? "").ToLowerInvariant().Contains(f))) continue;
				_list.AddItem(text);
				_list.SetItemTooltip(_list.ItemCount - 1, a.Id + "\n" + a.Description);
				_shown.Add(a);
			}
			int idx = _current != null ? _shown.IndexOf(_current) : -1;
			if (idx >= 0) _list.Select(idx);
		}

		private void Select(AchievementDef a)
		{
			_current = a;
			_form.Visible = a != null;
			if (a == null) return;
			_filling = true;
			_id.Text = a.Id; _name.Text = a.Name; _description.Text = a.Description ?? "";
			_mode.Selected = a.Mode == ProgressionConfig.AnyMode ? 0 : Math.Max(0, Array.FindIndex(Modes.All, m => m.Key == a.Mode) + 1);
			_style.Selected = Math.Max(0, Array.FindIndex(StyleLabels, s => s.key == a.Style));
			_goal.Selected = Math.Max(0, Array.FindIndex(GoalLabels, g => g.key == a.Goal));
			_style.Disabled = ProgressionConfig.IsMatchGoal(a.Goal);
			_count.Value = a.Count; _xp.Value = a.Xp;
			_enabled.ButtonPressed = a.Enabled; _hidden.ButtonPressed = a.Hidden;
			_filling = false;
			int idx = _shown.IndexOf(a);
			if (idx >= 0 && (!_list.IsSelected(idx))) _list.Select(idx);
		}

		/// <summary>La fiche a changé : on l'écrit dans le succès sélectionné (enregistré dans le fichier avec « Enregistrer »).</summary>
		private void WriteForm()
		{
			if (_filling || _current == null) return;
			var a = _current;
			a.Id = _id.Text.Trim(); a.Name = _name.Text; a.Description = _description.Text;
			a.Mode = _mode.Selected <= 0 ? ProgressionConfig.AnyMode : Modes.All[_mode.Selected - 1].Key;
			a.Goal = GoalLabels[Math.Max(0, _goal.Selected)].key;
			_style.Disabled = ProgressionConfig.IsMatchGoal(a.Goal);
			if (_style.Disabled) _style.Selected = 0;
			a.Style = StyleLabels[Math.Max(0, _style.Selected)].key;
			a.Count = (int)_count.Value; a.Xp = (int)_xp.Value;
			a.Enabled = _enabled.ButtonPressed; a.Hidden = _hidden.ButtonPressed;
			int idx = _shown.IndexOf(a);
			if (idx >= 0) _list.SetItemText(idx, ItemText(a));
			SetStatus("Modifié (pas encore enregistré).", false);
		}

		private string UniqueId(string start)
		{
			string id = start; int n = 2;
			while (_config.Achievements.Any(a => a.Id == id)) id = start + "_" + n++;
			return id;
		}

		private static AchievementDef Copy(AchievementDef a, string id) => new AchievementDef
		{
			Id = id, Name = a.Name + " (copie)", Description = a.Description, Mode = a.Mode, Style = a.Style, Goal = a.Goal, Count = a.Count, Xp = a.Xp, Enabled = a.Enabled, Hidden = a.Hidden,
		};

		private void AddNew(AchievementDef a)
		{
			int at = _current != null ? _config.Achievements.IndexOf(_current) + 1 : _config.Achievements.Count;
			_config.Achievements.Insert(Math.Clamp(at, 0, _config.Achievements.Count), a);
			_filter.Text = "";
			_current = a;
			RefreshList();
			Select(a);
			_name.GrabFocus();
			SetStatus("Succès ajouté (pas encore enregistré).", false);
		}

		private void Delete()
		{
			if (_current == null) return;
			int at = _config.Achievements.IndexOf(_current);
			string name = _current.Name;
			_config.Achievements.Remove(_current);
			_current = null;
			RefreshList();
			Select(_config.Achievements.Count == 0 ? null : _config.Achievements[Math.Clamp(at, 0, _config.Achievements.Count - 1)]);
			SetStatus($"« {name} » supprimé (pas encore enregistré). Les joueurs qui l'avaient débloqué le gardent dans la base, mais il n'est plus affiché.", false);
		}

		private void AddBasics()
		{
			int added = 0;
			foreach (var a in ProgressionConfig.BaseAchievements())
				if (_config.Achievements.All(x => x.Id != a.Id)) { _config.Achievements.Add(a); added++; }
			RefreshList();
			SetStatus(added == 0 ? "Les 28 succès de base sont déjà là." : $"{added} succès de base ajouté(s) (pas encore enregistré).", false);
		}
	}
}
#endif
