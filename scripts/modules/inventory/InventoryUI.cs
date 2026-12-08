using Godot;
using System;
using System.Collections.Generic;
using Openesport.Utils;

namespace Openesport.Inventory
{
	/// <summary>
	/// Interface de l'inventaire : invite de ramassage, barre des armes et panneau d'inventaire (Tab).
	/// </summary>
	public partial class DragButton : Button
	{
		public Godot.Collections.Dictionary DragData;
		public string DragText = "";
		public Func<Godot.Collections.Dictionary, bool> Accepts;
		public Action<Godot.Collections.Dictionary> Dropped;

		public override Variant _GetDragData(Vector2 atPosition)
		{
			if (DragData == null) return default;
			var preview = new PanelContainer { Modulate = new Color(1, 1, 1, 0.9f) };
			var box = new StyleBoxFlat { BgColor = new Color(0.16f, 0.18f, 0.21f, 0.95f), BorderColor = new Color(0.95f, 0.65f, 0.15f) };
			box.SetBorderWidthAll(2); box.SetCornerRadiusAll(4); box.SetContentMarginAll(8);
			preview.AddThemeStyleboxOverride("panel", box);
			preview.AddChild(new Label { Text = DragText });
			SetDragPreview(preview);
			return DragData;
		}

		public override bool _CanDropData(Vector2 atPosition, Variant data)
			=> Accepts != null && data.VariantType == Variant.Type.Dictionary && Accepts(data.AsGodotDictionary());

		public override void _DropData(Vector2 atPosition, Variant data) => Dropped?.Invoke(data.AsGodotDictionary());
	}

	/// <summary>Le fond de l'écran quand l'inventaire est ouvert : y déposer un objet le jette à terre.</summary>
	public partial class DropCatcher : Control
	{
		public Action<Godot.Collections.Dictionary> Dropped;
		public override bool _CanDropData(Vector2 atPosition, Variant data) => data.VariantType == Variant.Type.Dictionary && data.AsGodotDictionary().ContainsKey("src");
		public override void _DropData(Vector2 atPosition, Variant data) => Dropped?.Invoke(data.AsGodotDictionary());
	}

	public partial class InventoryUI : CanvasLayer
	{
		private static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.11f, 0.88f);
		private static readonly Color SlotColor = new Color(0.16f, 0.18f, 0.21f, 0.95f);
		private static readonly Color EmptySlotColor = new Color(0.11f, 0.12f, 0.14f, 0.8f);
		private static readonly Color AccentColor = new Color(0.95f, 0.65f, 0.15f);
		private static readonly Color DimTextColor = new Color(0.65f, 0.68f, 0.72f);

		public PlayerInventory Inventory;

		private Label _prompt;
		private Label _toast;
		private HBoxContainer _weaponBar;
		private CenterContainer _panelRoot;
		private DropCatcher _dropCatcher;
		private VBoxContainer _panelContent;

		private bool _dirty = true;
		private double _toastTime;

		private InputEvents _inputEvents;
		private GameManager _gameManager;

		public bool IsOpen => _panelRoot != null && _panelRoot.Visible;
		/// <summary>Le panneau d'inventaire du joueur local (le jeu en ligne le consulte : inventaire ouvert, on peut encore marcher).</summary>
		public static InventoryUI Current;

		/// <summary>
		/// Inventaire interdit (en ligne : compte à rebours avant l'avion, avion, chute libre). Il ne s'ouvre pas, et s'il était ouvert il se ferme
		/// tout seul : sinon la souris resterait libre et on ne pourrait plus ni le refermer (Tab est ignoré en l'air) ni sauter.
		/// </summary>
		public static bool Locked;

		public override void _Ready()
		{
			Current = this;
			// Au-dessus de la vue lunette
			Layer = 2;
			AddToGroup("game_hud");
			BuildLayout();

			Inventory.Changed += OnInventoryChanged;
			Inventory.Message += ShowMessage;

			_inputEvents = GetNode<InputManager>(GlobalPaths.Managers.INPUT_MANAGER).GetInputEvents();
			_inputEvents.OnInventoryToggleTriggered += Toggle;

			_gameManager = GetNode<GameManager>(GlobalPaths.Managers.GAME_MANAGER);
			_gameManager.GameStateChanged += OnGameStateChanged;
		}

		public override void _ExitTree()
		{
			if (Inventory != null)
			{
				Inventory.Changed -= OnInventoryChanged;
				Inventory.Message -= ShowMessage;
			}
			if (_inputEvents != null)
				_inputEvents.OnInventoryToggleTriggered -= Toggle;
			if (_gameManager != null)
				_gameManager.GameStateChanged -= OnGameStateChanged;
		}

		private string _ammoSignature = "";
		private double _ammoCheck;

		public override void _Process(double delta)
		{
			// le chargeur change à chaque tir : on redessine seulement quand un décompte a vraiment changé
			_ammoCheck -= delta;
			if (_ammoCheck <= 0 && Inventory != null)
			{
				_ammoCheck = 0.1;
				string sig = AmmoSignature();
				if (sig != _ammoSignature) { _ammoSignature = sig; _dirty = true; }
			}

			if (Locked && IsOpen) Close();

			if (_dirty)
			{
				_dirty = false;
				Refresh();
			}

			if (_toastTime > 0)
			{
				_toastTime -= delta;
				if (_toastTime <= 0)
					_toast.Text = "";
			}
		}

		private void OnInventoryChanged()
		{
			// Le rafraîchissement est différé : il peut être déclenché depuis un bouton du panneau
			_dirty = true;
		}

		private void ShowMessage(string text)
		{
			_toast.Text = text;
			_toastTime = 2.5;
		}

		private void OnGameStateChanged(int newState)
		{
			// Pause ou retour au menu : on ferme le panneau, l'InputManager gère la souris
			_panelRoot.Visible = false;
			_dropCatcher.Visible = false;
		}

		public void Toggle()
		{
			if (!Visible) return;
			Openesport.Diagnostics.LagTracer.Event("inventaire : ouvrir / fermer");
			if (_gameManager.GetCurrentState() != GameManager.GameState.Gameplay)
				return;

			bool open = !_panelRoot.Visible;
			if (open && Locked) return;
			_panelRoot.Visible = open;
			_dropCatcher.Visible = open;
			Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
			_dirty = true;
			Openesport.Online.SoundBank.Play(this, open ? "inventaire_ouvre" : "inventaire_ferme", null, -3f);
		}

		/// <summary>Ferme le panneau et rend la souris au jeu.</summary>
		public void Close()
		{
			if (!IsOpen) return;
			Openesport.Online.SoundBank.Play(this, "inventaire_ferme", null, -3f);
			_panelRoot.Visible = false;
			_dropCatcher.Visible = false;
			Input.MouseMode = Input.MouseModeEnum.Captured;
			_dirty = true;
		}

		// ------------------------------------------------------------------
		// Construction
		// ------------------------------------------------------------------

		private void BuildLayout()
		{
			var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			AddChild(root);

			_prompt = CreateCenteredLabel(root, 60, Colors.White, 20);
			_toast = CreateCenteredLabel(root, 95, AccentColor, 18);

			_weaponBar = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			_weaponBar.AddThemeConstantOverride("separation", 8);
			root.AddChild(_weaponBar);
			_weaponBar.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
			_weaponBar.GrowHorizontal = Control.GrowDirection.Begin;
			_weaponBar.GrowVertical = Control.GrowDirection.Begin;
			_weaponBar.OffsetRight = -20;
			_weaponBar.OffsetBottom = -20;
			_weaponBar.OffsetLeft = -20;
			_weaponBar.OffsetTop = -20;

			// fond de l'écran : un objet déposé ici (hors du panneau) est jeté à terre
			_dropCatcher = new DropCatcher { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
			_dropCatcher.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			_dropCatcher.Dropped = DropOnGround;
			root.AddChild(_dropCatcher);

			_panelRoot = new CenterContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
			root.AddChild(_panelRoot);
			_panelRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

			var panel = new PanelContainer();
			panel.AddThemeStyleboxOverride("panel", MakeBox(PanelColor, new Color(0.3f, 0.32f, 0.36f), 12));
			_panelRoot.AddChild(panel);

			_panelContent = new VBoxContainer();
			_panelContent.AddThemeConstantOverride("separation", 8);
			panel.AddChild(_panelContent);
		}

		private static Label CreateCenteredLabel(Control parent, float offsetFromCenter, Color color, int fontSize)
		{
			var label = new Label
			{
				HorizontalAlignment = HorizontalAlignment.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			label.AddThemeColorOverride("font_color", color);
			label.AddThemeColorOverride("font_outline_color", Colors.Black);
			label.AddThemeConstantOverride("outline_size", 6);
			label.AddThemeFontSizeOverride("font_size", fontSize);
			parent.AddChild(label);
			label.AnchorLeft = 0;
			label.AnchorRight = 1;
			label.AnchorTop = 0.5f;
			label.AnchorBottom = 0.5f;
			label.OffsetTop = offsetFromCenter;
			label.OffsetBottom = offsetFromCenter + 30;
			return label;
		}

		private static StyleBoxFlat MakeBox(Color background, Color border, int margin = 8)
		{
			var box = new StyleBoxFlat
			{
				BgColor = background,
				BorderColor = border
			};
			box.SetBorderWidthAll(2);
			box.SetCornerRadiusAll(4);
			box.SetContentMarginAll(margin);
			return box;
		}

		private static Label MakeLabel(string text, Color color, int fontSize = 16)
		{
			var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
			label.AddThemeColorOverride("font_color", color);
			label.AddThemeFontSizeOverride("font_size", fontSize);
			return label;
		}

		private static DragButton MakeSlotButton(string text, bool filled, Vector2 size, Action onLeft, Action onRight)
		{
			var button = new DragButton
			{
				Text = text,
				CustomMinimumSize = size,
				FocusMode = Control.FocusModeEnum.None,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				ClipText = true,
				Disabled = !filled
			};
			button.AddThemeFontSizeOverride("font_size", 14);

			var normal = MakeBox(filled ? SlotColor : EmptySlotColor, new Color(0.3f, 0.32f, 0.36f));
			button.AddThemeStyleboxOverride("normal", normal);
			button.AddThemeStyleboxOverride("disabled", normal);
			button.AddThemeStyleboxOverride("hover", MakeBox(SlotColor.Lightened(0.12f), AccentColor));
			button.AddThemeStyleboxOverride("pressed", MakeBox(SlotColor.Lightened(0.2f), AccentColor));

			if (filled)
			{
				if (onLeft != null)
					button.Pressed += onLeft;
				if (onRight != null)
				{
					button.GuiInput += ev =>
					{
						if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Right)
							onRight();
					};
				}
			}

			return button;
		}

		/// <summary>
		/// Case d'inventaire compacte : seulement l'image de l'objet (le nom et les détails s'affichent au survol de la souris),
		/// avec un petit nombre dans le coin pour les objets empilés.
		/// </summary>
		private static DragButton MakeIconSlot(Texture2D icon, string tooltip, bool filled, Vector2 size, Action onLeft, Action onRight, string badge = null)
		{
			var button = MakeSlotButton("", filled, size, onLeft, onRight);
			button.TooltipText = tooltip ?? "";
			if (icon != null)
			{
				button.Icon = icon;
				button.ExpandIcon = true;
				button.IconAlignment = HorizontalAlignment.Center;
				button.VerticalIconAlignment = VerticalAlignment.Center;
			}
			if (!string.IsNullOrEmpty(badge))
			{
				var count = MakeLabel(badge, Colors.White, 12);
				count.AddThemeColorOverride("font_outline_color", Colors.Black);
				count.AddThemeConstantOverride("outline_size", 4);
				count.HorizontalAlignment = HorizontalAlignment.Right;
				count.VerticalAlignment = VerticalAlignment.Bottom;
				count.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
				count.OffsetRight = -4; count.OffsetBottom = -1;
				button.AddChild(count);
			}
			return button;
		}

		private static Texture2D LoadIcon(string path) => !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

		// ------------------------------------------------------------------
		// Rafraîchissement
		// ------------------------------------------------------------------

		/// <summary>Règles d'arène : soins, boucliers et munitions se prennent en marchant dessus (l'invite le dit).</summary>
		public static bool WalkPickup;

		/// <summary>En ligne : ce ramassage doit-il être confirmé en maintenant la touche (arme alors qu'on en tient une, bouclier moins bon) ? L'invite le dit.</summary>
		public static System.Func<GroundItem, bool> HoldNeeded;

		private void Refresh()
		{
			var target = Inventory.Target;
			// arène (Deathmatch) : tout se prend en marchant dessus
			bool walk = WalkPickup && target != null;
			bool hold = target != null && HoldNeeded != null && HoldNeeded(target);
			_prompt.Text = target == null || IsOpen ? ""
				: walk ? I18n.T("Marcher dessus : {0}", target.GetPromptName())
				: hold ? I18n.T("[{1}] Maintenir : échanger contre {0}", target.GetPromptName(), GameSettings.KeyOf(InputManager.Actions.INTERACT))
				: $"[{GameSettings.KeyOf(InputManager.Actions.INTERACT)}] Ramasser : {target.GetPromptName()}";
			// l'invite prend la couleur du niveau de l'objet visé (blanc, bleu, violet, rouge)
			_prompt.AddThemeColorOverride("font_color", target != null ? ItemTierStyle.ColorOf(target.Tier) : Colors.White);

			RefreshWeaponBar();
			if (IsOpen)
				RefreshPanel();
		}

		private static void Clear(Node container)
		{
			foreach (var child in container.GetChildren())
			{
				container.RemoveChild(child);
				child.QueueFree();
			}
		}

		private static Godot.Collections.Dictionary Data(string src, int index) => new Godot.Collections.Dictionary { ["src"] = src, ["index"] = index };

		/// <summary>
		/// Un emplacement d'arme (ou son viseur) accepte : l'autre arme (les deux armes échangent leur place), le viseur de l'autre arme
		/// (il passe directement d'une arme à l'autre) ou un viseur du sac (si l'arme en prend un).
		/// </summary>
		private void SetOpticTarget(DragButton button, int slot, WeaponSlotState weapon)
		{
			bool takesOptic = weapon != null && weapon.Definition.AcceptsOptic;
			button.Disabled = false;
			button.Accepts = d =>
			{
				string src = d["src"].AsString();
				int i = d["index"].AsInt32();
				return src switch
				{
					"weapon" => i != slot,
					"optic" => takesOptic && i != slot,
					"bag" => takesOptic && i >= 0 && i < Inventory.Items.Count && Inventory.Items[i].Definition?.Type == ItemType.Optic,
					_ => false,
				};
			};
			button.Dropped = d =>
			{
				int i = d["index"].AsInt32();
				switch (d["src"].AsString())
				{
					case "weapon": Inventory.SwapWeapons(); break;
					case "optic": Inventory.MoveOptic(i, slot); break;
					case "bag": Inventory.EquipOpticOn(slot, i); break;
				}
			};
		}

		/// <summary>Un objet lâché hors du panneau est jeté à terre.</summary>
		private void DropOnGround(Godot.Collections.Dictionary d)
		{
			int i = d["index"].AsInt32();
			switch (d["src"].AsString())
			{
				case "bag": Inventory.DropItem(i); break;
				case "weapon": Inventory.DropWeapon(i); break;
				case "optic": Inventory.DropOptic(i); break;
				case "shield": Inventory.DropShield(); break;
				case "backpack": Inventory.DropBackpack(); break;
			}
		}

		private static readonly string[] AmmoTypeNames = { null, "9mm", "rifle", "shell", "sniper" };

		/// <summary>
		/// Munitions d'une arme : « chargeur / total » où le total est le chargeur plus les munitions du sac
		/// (ex. « 30 / 150 » = 30 dans le chargeur, 120 en réserve). Null pour le couteau.
		/// </summary>
		private string AmmoText(WeaponSlotState weapon)
		{
			var core = weapon?.Definition == null ? null : OpenEsport.Core.ItemDefs.ByName(weapon.Definition.Id);
			var wd = core == null ? null : OpenEsport.Core.WeaponDefs.Get(core.Id);
			if (wd == null || wd.Melee || wd.AmmoType == 0 || wd.AmmoType >= AmmoTypeNames.Length) return null;
			int magazine = weapon.Magazine < 0 ? wd.MagazineSize : weapon.Magazine;
			int reserve = Inventory.GetAmmo(AmmoTypeNames[wd.AmmoType]);
			return $"{magazine} / {magazine + reserve}";
		}

		/// <summary>Résumé de tous les décomptes : quand il change, la barre d'armes est redessinée.</summary>
		private string AmmoSignature()
		{
			var sb = new System.Text.StringBuilder();
			foreach (var w in Inventory.Weapons) sb.Append(AmmoText(w)).Append(w?.ItemId).Append('|');
			return sb.ToString();
		}

		private string WeaponText(WeaponSlotState weapon)
		{
			if (weapon == null)
				return "—";
			string text = weapon.Definition.DisplayName;
			string ammo = AmmoText(weapon);
			if (ammo != null) text += "\n" + ammo;
			var optic = weapon.Optic;
			return optic != null ? $"{text}\n{optic.DisplayName}" : text;
		}

		/// <summary>Touche de l'emplacement d'arme <paramref name="i"/> (après les armes : mains nues), selon les réglages des contrôles.</summary>
		private string SlotKey(int i) => GameSettings.KeyOf(i == 0 ? InputManager.Actions.WEAPON_SLOT_1 : i == 1 ? InputManager.Actions.WEAPON_SLOT_2 : InputManager.Actions.HOLSTER);

		private void RefreshWeaponBar()
		{
			Clear(_weaponBar);

			for (int i = 0; i <= Inventory.Weapons.Length; i++)
			{
				bool isHands = i == Inventory.Weapons.Length;
				bool active = isHands ? Inventory.ActiveWeapon < 0 : Inventory.ActiveWeapon == i;
				string text = isHands ? I18n.T("Mains nues") : WeaponText(Inventory.Weapons[i]);

				var card = new PanelContainer
				{
					CustomMinimumSize = new Vector2(isHands ? 110 : 170, 56),
					MouseFilter = Control.MouseFilterEnum.Ignore
				};
				var cardWeapon = isHands ? null : Inventory.Weapons[i];
				var idleBorder = cardWeapon != null ? ItemTierStyle.ColorOf(cardWeapon.Tier).Darkened(0.35f) : new Color(0.3f, 0.32f, 0.36f);
				card.AddThemeStyleboxOverride("panel", MakeBox(PanelColor, active ? AccentColor : idleBorder));

				var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
				row.AddThemeConstantOverride("separation", 8);
				// l'image de l'arme plutôt que sa touche (les touches peuvent être changées : elles restent dans les aides)
				if (isHands) row.AddChild(MakeLabel(SlotKey(i), active ? AccentColor : DimTextColor, 20));       // mains nues : pas d'image, on garde sa touche
				var weaponIcon = isHands || Inventory.Weapons[i] == null ? null : ItemIcons.Get(Inventory.Weapons[i].ItemId);
				if (weaponIcon != null)
					row.AddChild(new TextureRect
					{
						Texture = weaponIcon, CustomMinimumSize = new Vector2(64, 44), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
						StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
						Modulate = active ? Colors.White : new Color(0.75f, 0.75f, 0.78f),
					});
				var weaponForColor = isHands ? null : Inventory.Weapons[i];
				var nameColor = weaponForColor != null ? ItemTierStyle.ColorOf(weaponForColor.Tier) : (active ? Colors.White : DimTextColor);
				if (weaponForColor != null && !active) nameColor = nameColor.Darkened(0.25f);
				row.AddChild(MakeLabel(text, nameColor, 14));
				card.AddChild(row);
				_weaponBar.AddChild(card);
			}
		}

		/// <summary>Image à gauche du texte d'un bouton, à la taille voulue.</summary>
		private static void SetIcon(Button button, Texture2D tex, int size)
		{
			if (tex == null) return;
			button.Icon = tex;
			button.IconAlignment = HorizontalAlignment.Left;
			button.AddThemeConstantOverride("icon_max_width", size);
		}

		/// <summary>Image à gauche du texte d'un bouton, à la taille voulue.</summary>
		private static void SetIcon(Button button, string path, int size)
		{
			if (!ResourceLoader.Exists(path)) return;
			var tex = GD.Load<Texture2D>(path);
			if (tex == null) return;
			var img = tex.GetImage();
			img.Resize(size * 3 / 2, size, Image.Interpolation.Lanczos);
			button.Icon = ImageTexture.CreateFromImage(img);
			button.IconAlignment = HorizontalAlignment.Left;
		}

		/// <summary>
		/// Panneau d'inventaire (Tab) : un rectangle compact au milieu de l'écran, fait d'images seulement (le nom de chaque objet
		/// s'affiche au survol). Il laisse de la place tout autour pour y lâcher un objet à jeter, et ne recouvre pas le reste de l'interface.
		/// </summary>
		private void RefreshPanel()
		{
			Clear(_panelContent);
			const float Cell = 58f;

			// en-tête : titre et sac à dos
			var header = new HBoxContainer();
			header.AddThemeConstantOverride("separation", 10);
			_panelContent.AddChild(header);
			header.AddChild(MakeLabel(I18n.T("Inventaire"), Colors.White, 16));
			string backpack = Inventory.BackpackLevel > 1 ? I18n.T("Sac à dos niv. {0} ({1})", Inventory.BackpackLevel, ItemTierStyle.NameOf(ItemTierStyle.TierOfBackpackLevel(Inventory.BackpackLevel))) : I18n.T("Sans sac à dos");
			var bagInfo = MakeLabel($"{backpack} — {Inventory.BagUsed} / {Inventory.Capacity}",
				Inventory.BackpackLevel > 1 ? ItemTierStyle.ColorOf(ItemTierStyle.TierOfBackpackLevel(Inventory.BackpackLevel)) : DimTextColor, 12);
			bagInfo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
			bagInfo.HorizontalAlignment = HorizontalAlignment.Right;
			bagInfo.VerticalAlignment = VerticalAlignment.Center;
			header.AddChild(bagInfo);

			// --- armes (chacune avec son viseur dessous) et bouclier ---
			var gearRow = new HBoxContainer();
			gearRow.AddThemeConstantOverride("separation", 8);
			_panelContent.AddChild(gearRow);
			for (int i = 0; i < Inventory.Weapons.Length; i++)
			{
				int slot = i;
				var weapon = Inventory.Weapons[i];
				bool active = Inventory.ActiveWeapon == i;
				var column = new VBoxContainer();
				column.AddThemeConstantOverride("separation", 4);
				gearRow.AddChild(column);

				string tip = I18n.T("Vide");
				if (weapon != null)
				{
					tip = $"{SlotKey(i)} — {weapon.Definition.DisplayName}  [{ItemTierStyle.NameOf(weapon.Tier)}]";
					string ammoLine = AmmoText(weapon);
					if (ammoLine != null) tip += $"\n{ammoLine}";
				}
				var weaponButton = MakeIconSlot(weapon != null ? ItemIcons.Get(weapon.ItemId) : null, tip, weapon != null, new Vector2(Cell * 2f + 4f, Cell),
					() => Inventory.SelectWeapon(slot), () => Inventory.DropWeapon(slot), weapon != null ? AmmoText(weapon) : SlotKey(i));
				if (weapon != null)
				{
					var tierColor = ItemTierStyle.ColorOf(weapon.Tier);
					weaponButton.AddThemeStyleboxOverride("normal", MakeBox(SlotColor, active ? AccentColor : tierColor.Darkened(0.2f)));
					weaponButton.DragData = Data("weapon", slot); weaponButton.DragText = weapon.Definition.DisplayName;
				}
				else if (active)
					weaponButton.AddThemeStyleboxOverride("normal", MakeBox(SlotColor, AccentColor));
				SetOpticTarget(weaponButton, slot, weapon);
				column.AddChild(weaponButton);

				bool acceptsOptic = weapon != null && weapon.Definition.AcceptsOptic;
				string opticTip = weapon?.Optic != null ? weapon.Optic.DisplayName : acceptsOptic ? I18n.T("Viseur : aucun") : "";
				var opticButton = MakeIconSlot(weapon?.Optic != null ? ItemIcons.Get(weapon.OpticId) : null, opticTip, weapon?.Optic != null, new Vector2(Cell * 2f + 4f, 34f),
					() => Inventory.UnequipOptic(slot), null);
				if (weapon?.Optic != null) { opticButton.DragData = Data("optic", slot); opticButton.DragText = weapon.Optic.DisplayName; }
				SetOpticTarget(opticButton, slot, weapon);
				column.AddChild(opticButton);
			}

			bool hasShield = Inventory.ShieldTier >= 0;
			string shieldTip = hasShield
				? $"Bouclier {ItemTierStyle.NameOf(Inventory.ShieldTier)} — {ItemTierStyle.ShieldPoints(Inventory.ShieldTier)} PS"
				: I18n.T("Pas de bouclier");
			var shieldButton = MakeIconSlot(hasShield ? LoadIcon(ItemTierStyle.ShieldIcon(Inventory.ShieldTier)) : null, shieldTip, hasShield, new Vector2(Cell, Cell + 38f),
				null, () => Inventory.DropShield());
			if (hasShield)
			{
				shieldButton.AddThemeStyleboxOverride("normal", MakeBox(SlotColor, ItemTierStyle.ColorOf(Inventory.ShieldTier).Darkened(0.2f)));
				shieldButton.DragData = Data("shield", 0); shieldButton.DragText = "Bouclier";
			}
			gearRow.AddChild(shieldButton);

			// sac à dos porté, à côté de l'armure : on le jette comme le reste (les objets des cases perdues tombent avec)
			bool hasBag = Inventory.BackpackLevel > 1;
			string bagId = hasBag ? ItemDatabase.BackpackIdForLevel(Inventory.BackpackLevel) : null;
			int bagTier = hasBag ? ItemTierStyle.TierOfBackpackLevel(Inventory.BackpackLevel) : 0;
			var bagButton = MakeIconSlot(hasBag ? ItemIcons.Get(bagId) : null, backpack, hasBag, new Vector2(Cell, Cell + 38f),
				null, () => Inventory.DropBackpack());
			if (hasBag)
			{
				bagButton.AddThemeStyleboxOverride("normal", MakeBox(SlotColor, ItemTierStyle.ColorOf(bagTier).Darkened(0.2f)));
				bagButton.DragData = Data("backpack", 0); bagButton.DragText = ItemDatabase.Get(bagId)?.DisplayName ?? backpack;
			}
			gearRow.AddChild(bagButton);

			// --- sac à dos : une grille de petites cases ; les premières piles de grenades vont dans leurs cases à part, plus bas ---
			var bagIndices = new List<int>();
			var grenadeIndices = new List<int>();
			for (int i = 0; i < Inventory.Items.Count; i++)
			{
				if (PlayerInventory.IsGrenade(Inventory.Items[i]) && grenadeIndices.Count < PlayerInventory.GrenadeSlots) grenadeIndices.Add(i);
				else bagIndices.Add(i);
			}
			var grid = new GridContainer { Columns = Mathf.Max(1, Inventory.Capacity / 2) };
			grid.AddThemeConstantOverride("h_separation", 4);
			grid.AddThemeConstantOverride("v_separation", 4);
			_panelContent.AddChild(grid);
			for (int i = 0; i < Inventory.Capacity; i++)
				grid.AddChild(BagSlot(i < bagIndices.Count ? bagIndices[i] : -1, Cell));

			// --- cases à part pour les grenades, sous le sac ---
			var grenadeRow = new HBoxContainer();
			grenadeRow.AddThemeConstantOverride("separation", 4);
			var spacer = new Control { CustomMinimumSize = new Vector2(0, 6) };
			_panelContent.AddChild(spacer);
			grenadeRow.AddChild(MakeLabel(I18n.T("Grenades"), DimTextColor, 12));
			_panelContent.AddChild(grenadeRow);
			for (int i = 0; i < PlayerInventory.GrenadeSlots; i++)
			{
				var cell = BagSlot(i < grenadeIndices.Count ? grenadeIndices[i] : -1, Cell);
				cell.AddThemeStyleboxOverride("normal", MakeBox(SlotColor, AccentColor.Darkened(0.45f)));
				grenadeRow.AddChild(cell);
			}

			// aide : en petit, sur la largeur du panneau
			HelpLine(Cell);
		}

		/// <summary>Une case du sac (ou de grenade) montrant l'objet <paramref name="index"/> du sac, −1 = case vide.</summary>
		private DragButton BagSlot(int index, float Cell)
		{
				var stack = index >= 0 && index < Inventory.Items.Count ? Inventory.Items[index] : null;
				var def = stack?.Definition;
				bool stacked = def != null && (def.Type == ItemType.Ammo || def.Type == ItemType.Consumable || def.Type == ItemType.Grenade);
				string tip = def == null ? "" : stacked ? $"{def.DisplayName}  x{stack.Count}" : def.DisplayName;
				Texture2D icon = def == null ? null : def.Type == ItemType.Consumable && def.IconPath != null ? LoadIcon(def.IconPath) : ItemIcons.Get(def.Id);
				var slotButton = MakeIconSlot(icon, tip, def != null, new Vector2(Cell, Cell),
					def != null && def.Type == ItemType.Optic ? () => Inventory.EquipOpticFromBackpack(index)
						: def != null && def.Type == ItemType.Consumable ? () => Inventory.UseConsumable(def.Id) : null,
					() => Inventory.DropItem(index), stacked ? $"x{stack.Count}" : null);
				if (def != null) { slotButton.DragData = Data("bag", index); slotButton.DragText = def.DisplayName; }
				// on peut y ranger le viseur d'une arme (glissé hors de l'arme)
				slotButton.Disabled = false;
				slotButton.Accepts = d => d["src"].AsString() == "optic";
				slotButton.Dropped = d => Inventory.UnequipOptic(d["index"].AsInt32());
				return slotButton;
		}

		private void HelpLine(float Cell)
		{
			var help = MakeLabel(
				I18n.T("Clic gauche : équiper un viseur, prendre une arme, utiliser un soin  —  Clic droit : jeter  —  Glisser-déposer : un viseur sur une arme pour l'équiper, un objet hors du panneau pour le jeter  —  {0} : fermer", GameSettings.KeyOf(InputManager.Actions.INVENTORY)),
				DimTextColor, 11);
			help.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			help.CustomMinimumSize = new Vector2(Mathf.Max(Cell * 4f + 30f, Mathf.Max(1, Inventory.Capacity / 2) * (Cell + 4f)), 0);
			_panelContent.AddChild(help);
		}
	}
}
