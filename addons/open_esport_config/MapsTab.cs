#if TOOLS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using OpenEsport.Core;

namespace Openesport.EditorTools
{
	/// <summary>
	/// Onglet « Cartes en jeu » : la carte en cours de chaque mode, pour tout le monde, et la rotation (plusieurs cartes qui se succèdent toutes les X minutes ou heures).
	/// Enregistré dans netcode/maps.json, que le matchmaking relit dès qu'il change (en ligne : commit, push, puis git pull sur le serveur, sans redémarrage).
	/// Les étapes de tournoi peuvent imposer leur carte (éditeur de tournoi du jeu).
	/// </summary>
	[Tool]
	public partial class MapsTab : ScrollContainer
	{
		private static string FilePath => ProjectSettings.GlobalizePath("res://netcode/maps.json");

		private sealed class ModeRow
		{
			public ModeInfo Mode;
			public List<MapInfo> Maps;
			public OptionButton Current;
			public readonly List<CheckBox> Rotation = new List<CheckBox>();
			public SpinBox Every;
			public OptionButton Unit;
			public Label Now;
		}

		private readonly List<ModeRow> _rows = new List<ModeRow>();
		private Label _status;
		private MapRotation _loaded = new MapRotation();

		public override void _Ready()
		{
			HorizontalScrollMode = ScrollMode.Disabled;
			var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			box.AddThemeConstantOverride("separation", 8);
			AddChild(box);
			box.AddChild(new Label { Text = "Carte en cours de chaque mode, pour tout le monde. Plusieurs cartes cochées : elles se succèdent (rotation), en commençant par la carte en cours au moment de l'enregistrement.", AutowrapMode = TextServer.AutowrapMode.WordSmart });
			box.AddChild(new Label { Text = "Les parties déjà lancées gardent leur carte ; une salle d'attente où des joueurs attendent aussi. Une étape de tournoi peut imposer sa carte (éditeur de tournoi du jeu).", AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(0.75f, 0.8f, 0.9f) });

			_loaded = MapRotation.Load(FilePath);
			foreach (var mode in Modes.All)
			{
				var maps = Maps.ForMode(mode.Mode).ToList();
				var row = new ModeRow { Mode = mode, Maps = maps };
				var entry = _loaded.For(mode.Mode);
				var current = _loaded.Current(mode.Mode, DateTime.UtcNow);

				box.AddChild(new HSeparator());
				var title = new Label { Text = mode.Label };
				title.AddThemeFontSizeOverride("font_size", 16);
				box.AddChild(title);

				var line = new HBoxContainer();
				line.AddThemeConstantOverride("separation", 10);
				line.AddChild(new Label { Text = "Carte en cours :" });
				row.Current = new OptionButton();
				foreach (var m in maps) row.Current.AddItem(m.Label);
				row.Current.Selected = Math.Max(0, maps.FindIndex(m => m.Key == current.Key));
				line.AddChild(row.Current);
				box.AddChild(line);

				if (maps.Count > 1)
				{
					var rot = new HBoxContainer();
					rot.AddThemeConstantOverride("separation", 10);
					rot.AddChild(new Label { Text = "En rotation :" });
					foreach (var m in maps)
					{
						var check = new CheckBox { Text = m.Label, ButtonPressed = entry != null && entry.Maps.Count > 1 && entry.Maps.Contains(m.Key) };
						row.Rotation.Add(check);
						rot.AddChild(check);
					}
					rot.AddChild(new Label { Text = "  chaque carte pendant" });
					row.Every = new SpinBox { MinValue = 1, MaxValue = 999, Value = entry?.Every ?? 60 };
					rot.AddChild(row.Every);
					row.Unit = new OptionButton();
					row.Unit.AddItem("minutes"); row.Unit.AddItem("heures");
					row.Unit.Selected = entry?.Unit == "hours" ? 1 : 0;
					rot.AddChild(row.Unit);
					box.AddChild(rot);
				}
				row.Now = new Label { Modulate = new Color(0.55f, 0.95f, 0.7f) };
				box.AddChild(row.Now);
				_rows.Add(row);
			}

			box.AddChild(new HSeparator());
			var buttons = new HBoxContainer();
			var save = new Button { Text = "Enregistrer (netcode/maps.json)" };
			save.Pressed += Save;
			buttons.AddChild(save);
			var reset = new Button { Text = "Tout par défaut (Frontière V3 en battle royale)" };
			reset.Pressed += () =>
			{
				foreach (var r in _rows) { r.Current.Selected = Math.Max(0, r.Maps.FindIndex(m => m.Key == Maps.DefaultFor(r.Mode.Mode).Key)); foreach (var c in r.Rotation) c.ButtonPressed = false; }
				Save();
			};
			buttons.AddChild(reset);
			box.AddChild(buttons);
			_status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
			box.AddChild(_status);
			box.AddChild(new Label { Text = "En ligne : commit et push, puis git pull sur le serveur. Le matchmaking relit le fichier tout seul (pas besoin de redémarrer).", AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(0.75f, 0.8f, 0.9f) });
			ShowCurrent(_loaded);
		}

		private void ShowCurrent(MapRotation rotation)
		{
			var now = DateTime.UtcNow;
			foreach (var r in _rows)
			{
				var map = rotation.Current(r.Mode.Mode, now, out var until);
				r.Now.Text = until == DateTime.MaxValue ? $"En ce moment : {map.Label}" : $"En ce moment : {map.Label}, jusqu'à {until.ToLocalTime():dd/MM HH:mm}";
			}
		}

		private void Save()
		{
			var rotation = new MapRotation();
			var since = DateTime.UtcNow;
			foreach (var r in _rows)
			{
				var current = r.Maps[Math.Max(0, r.Current.Selected)];
				var list = new List<string> { current.Key };
				for (int i = 0; i < r.Rotation.Count; i++)
					if (r.Rotation[i].ButtonPressed && r.Maps[i].Key != current.Key) list.Add(r.Maps[i].Key);
				bool isDefault = list.Count == 1 && current.Key == Maps.DefaultFor(r.Mode.Mode).Key;
				if (isDefault && r.Mode.Mode != GameMode.BattleRoyale) continue;          // rien à écrire : la carte par défaut du mode
				// une rotation inchangée garde son départ : la carte du moment ne change pas à chaque enregistrement
				var old = _loaded.For(r.Mode.Mode);
				int every = (int)(r.Every?.Value ?? 60);
				string unit = r.Unit?.Selected == 1 ? "hours" : "minutes";
				bool same = old != null && old.Maps.SequenceEqual(list) && old.Every == every && old.Unit == unit;
				rotation.Modes[r.Mode.Key] = new MapRotationEntry { Maps = list, Every = every, Unit = unit, Since = same ? old.Since : since };
			}
			try
			{
				File.WriteAllText(FilePath, rotation.ToJson().Replace("\r\n", "\n") + "\n");
				_loaded = rotation;
				ShowCurrent(rotation);
				_status.Text = $"Enregistré : {FilePath}";
			}
			catch (Exception e) { _status.Text = "Échec de l'enregistrement : " + e.Message; }
		}
	}
}
#endif
