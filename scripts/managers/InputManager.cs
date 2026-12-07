using Godot;
using System;
using System.Collections.Generic;
using Openesport.Utils;

public partial class InputManager : Node
{
	private GameManager _gameManager;
	private LogManager _logManager;
	private InputEvents _inputEvents;
	private bool _wasF1Pressed = false;

	// Propriété pour le mode bascule du sprint
	public bool SprintToggleMode { get; set; } = false;

	// Propriété indiquant si le joueur est dans le menu ingame
	public bool IsInGameMenu { get; set; } = false;

	// Liste des actions disponibles dans le jeu
	public static class Actions
	{
		public const string MOVE_FORWARD = "move_forward";
		public const string MOVE_BACK = "move_back";
		public const string MOVE_LEFT = "move_left";
		public const string MOVE_RIGHT = "move_right";
		public const string JUMP = "jump";
		public const string SPRINT = "sprint";
		public const string CROUCH = "crouch";
		public const string SLIDE = "slide";
		public const string SHOOT = "shoot";
		public const string RELOAD = "reload";
		public const string SWITCH_WEAPON = "switch_weapon";
		public const string UI_CANCEL = "ui_cancel";
		public const string DEBUG_F1 = "debug_f1";
		public const string INGAME_MENU_F2 = "ingame_menu_f2";
		public const string MOVE_FLY_MODE = "move_fly_mode";
		public const string FLY = "fly";
		public const string AIM = "aim";
		public const string INTERACT = "interact";
		public const string WEAPON_SLOT_1 = "weapon_slot_1";
		public const string WEAPON_SLOT_2 = "weapon_slot_2";
		public const string HOLSTER = "holster";
		public const string INVENTORY = "inventory";
		/// <summary>Arme suivante / précédente (molette haut / bas par défaut).</summary>
		public const string WEAPON_NEXT = "weapon_next";
		public const string WEAPON_PREV = "weapon_prev";
		public const string USE_HEAL = "use_heal";
		public const string USE_SHIELD = "use_shield";
		public const string USE_BOTH = "use_both";
		public const string DROP_SHIELD = "drop_shield";
		public const string THROW_GRENADE = "throw_grenade";
		public const string NEXT_GRENADE = "next_grenade";
		public const string DROP_BOMB = "drop_bomb";
		public const string PING = "ping";
		public const string GRENADE_MENU = "grenade_menu";
		/// <summary>Légendes : capacité tactique et capacité ultime.</summary>
		public const string TACTICAL = "legend_tactical";
		public const string ULTIMATE = "legend_ultimate";
	}

	// Configuration par défaut des touches
	private Dictionary<string, InputEvent> _defaultBindings;

	// Signaux pour les inputs
	[Signal]
	public delegate void MouseMotionEventHandler(Vector2 motion);

	[Signal]
	public delegate void MouseButtonPressedEventHandler(int button);

	[Signal]
	public delegate void MouseButtonReleasedEventHandler(int button);

	[Signal]
	public delegate void KeyPressedEventHandler(int key);

	[Signal]
	public delegate void KeyReleasedEventHandler(int key);

	public override void _Ready()
	{
		_logManager = GetNode<LogManager>(GlobalPaths.Managers.LOG_MANAGER);
		_gameManager = GetNode<GameManager>(GlobalPaths.Managers.GAME_MANAGER);
		_inputEvents = new InputEvents();
		_logManager.Info("[InputManager] _Ready appelé");
		
		// S'abonner au signal de changement d'état
		_gameManager.GameStateChanged += OnGameStateChanged;
		
		// Initialiser les actions
		InitializeInputMap();
	}

	/// <summary>
	/// Vrai tant qu'un clic commencé hors du jeu (menu, inventaire) n'est pas relâché : ce clic ne doit pas devenir un tir ou une visée.
	/// Cliquer « Reprendre » recapture la souris alors que le bouton est encore enfoncé.
	/// </summary>
	public static bool ClickGuard { get; private set; }
	/// <summary>Un menu à la souris (menu circulaire) est ouvert : pas de tir ni de visée.</summary>
	public static bool UiBlock { get; set; }
	/// <summary>Le clic en cours ne doit pas tirer (il a servi à valider un menu).</summary>
	public static void ArmClickGuard() { ClickGuard = true; }
	/// <summary>En l'air (avion, chute libre) : TAB sert à passer le commandement du saut, pas à ouvrir l'inventaire.</summary>
	public static bool AirborneLock { get; set; }

	private void OnGameStateChanged(int newState)
	{
		var state = (GameManager.GameState)newState;
		ClickGuard = true;
		
		switch (state)
		{
			case GameManager.GameState.MainMenu:
			case GameManager.GameState.Pause:
				ReleaseMouse();
				break;
			case GameManager.GameState.Gameplay:
				CaptureMouse();
				break;
		}
	}

	public override void _Input(InputEvent @event)
	{
		// Gestion des événements de souris
		if (@event is InputEventMouseMotion mouseMotion)
		{
			_inputEvents.UpdateMouseMotion(mouseMotion.Relative);
		}
		else if (@event is InputEventMouseButton mouseButton)
		{
			if (mouseButton.Pressed)
			{
				// pas de clic « de jeu » quand un menu est ouvert
				if (_gameManager.GetCurrentState() != GameManager.GameState.Gameplay)
					return;
				_inputEvents.UpdateMouseButton((int)mouseButton.ButtonIndex, true);
				
				// molette : un cran déclenche les actions auxquelles elle est attribuée (réglages des commandes)
				if (IsWheel(mouseButton.ButtonIndex))
					foreach (var action in WheelActions)
						if (@event.IsActionPressed(action))
							FireEdge(action);
			}
			else
			{
				_inputEvents.UpdateMouseButton((int)mouseButton.ButtonIndex, false);
			}
		}
		// Gestion des événements clavier
		else if (@event is InputEventKey keyEvent)
		{
			if (keyEvent.Pressed)
			{
				//_logManager.Info("[InputManager] Touche pressée, émission du signal KeyPressed");
				HandleKeyPress(keyEvent);
				//_logManager.Info("[InputManager] Signal KeyPressed émis");
			}
			else
			{
				EmitSignal(SignalName.KeyReleased, (int)keyEvent.Keycode);
			}
		}
	}

	public override void _Process(double delta)
	{
		ProcessInput(delta);
	}

	private void ProcessInput(double delta)
	{
		// Gestion du menu debug (F1)
		bool isF1Pressed = Input.IsActionPressed(Actions.DEBUG_F1);
		bool isF1Released = Input.IsActionJustReleased(Actions.DEBUG_F1);

		if (_wasF1Pressed && isF1Released)
		{
			ToggleInGameMenu();
		}
		_wasF1Pressed = isF1Pressed;

		// Mise à jour des états d'input (mouvement, tir, etc.)
		UpdateMovementInputs();
		UpdateActionInputs();

		// Gestion du menu in-game (F2)
		bool isF2Pressed = Input.IsActionPressed(Actions.INGAME_MENU_F2);
		bool isF2Released = Input.IsActionJustReleased(Actions.INGAME_MENU_F2);

		if (isF2Pressed && isF2Released)
		{
			_inputEvents.TriggerInGameMenuToggle(!IsInGameMenu);
		}
	}

	private void HandleKeyPress(InputEventKey keyEvent)
	{
		//_logManager.Info("[InputManager] Émission du signal KeyPressed");
		EmitSignal(SignalName.KeyPressed, (int)keyEvent.Keycode);
		//_logManager.Info("[InputManager] Signal KeyPressed émis");

		switch (keyEvent.Keycode)
		{
			case Key.Escape:
				HandleEscapeKey();
				break;
		}
	}

	private void HandleEscapeKey()
	{
		var currentState = _gameManager.GetCurrentState();
		// inventaire ouvert : Échap le ferme, sans ouvrir le menu du jeu (une seconde pression, inventaire fermé, ouvre le menu)
		var inventory = Openesport.Inventory.InventoryUI.Current;
		if (currentState == GameManager.GameState.Gameplay && inventory != null && IsInstanceValid(inventory) && inventory.IsOpen)
		{
			inventory.Close();
			return;
		}
		switch (currentState)
		{
			case GameManager.GameState.Gameplay:
				_gameManager.ChangeState(GameManager.GameState.Pause);
				break;
			case GameManager.GameState.Pause:
				_logManager.Info("[InputManager] HandleEscapeKey appelé");
				_gameManager.ChangeState(GameManager.GameState.Gameplay);
				break;
			default:
				break;
		}
	}

	private void ToggleInGameMenu()
	{
		IsInGameMenu = !IsInGameMenu;
		_logManager.Info($"[InputManager] InGameMenu basculé: {IsInGameMenu}");
		_inputEvents.TriggerInGameMenuToggle(IsInGameMenu);
	}

	private void UpdateMovementInputs()
	{
		// Calcul du vecteur de mouvement
		Vector2 movementVector = Vector2.Zero;
		if (Input.IsActionPressed(Actions.MOVE_LEFT))
			movementVector.Y -= 1;
		if (Input.IsActionPressed(Actions.MOVE_RIGHT))
			movementVector.Y += 1;
		if (Input.IsActionPressed(Actions.MOVE_FORWARD))
		{
			movementVector.X += 1;
		}
		if (Input.IsActionPressed(Actions.MOVE_BACK))
		{
			movementVector.X -= 1;
		}

		if (movementVector != Vector2.Zero)
			movementVector = movementVector.Normalized();

		_inputEvents.UpdateMovementVector(movementVector);

		// Mise à jour du sprint, accroupissement, saut et slide
		bool isSprinting = Input.IsActionPressed(Actions.SPRINT);
		_inputEvents.UpdateSprintState(isSprinting);

		bool isCrouching = Input.IsActionPressed(Actions.CROUCH);
		_inputEvents.UpdateCrouchState(isCrouching);

		bool isJumping = Input.IsActionJustPressed(Actions.JUMP);
		_inputEvents.UpdateJumpState(isJumping);

		bool isSliding = Input.IsActionPressed(Actions.SPRINT) && Input.IsActionPressed(Actions.CROUCH);
		_inputEvents.UpdateSlideState(isSliding);
	}

	private void UpdateActionInputs()
	{
		// Gestion du tir, rechargement et changement d'arme
		bool menuOpen = _gameManager.GetCurrentState() != GameManager.GameState.Gameplay;
		if (ClickGuard && !Input.IsActionPressed(Actions.SHOOT) && !Input.IsActionPressed(Actions.AIM))
			ClickGuard = false; // le clic du menu est relâché
		bool blocked = menuOpen || ClickGuard || UiBlock;

		bool isShooting = !blocked && Input.IsActionPressed(Actions.SHOOT);
		_inputEvents.UpdateShootState(isShooting);

		bool isAiming = !blocked && Input.IsActionPressed(Actions.AIM);
		_inputEvents.UpdateAimState(isAiming);

		bool isReloading = Input.IsActionPressed(Actions.RELOAD);
		_inputEvents.UpdateReloadState(isReloading);

		if (Edge(Actions.RELOAD))
		{
			_inputEvents.TriggerReload();
		}

		if (Input.IsActionJustPressed(Actions.SWITCH_WEAPON))
		{
			_inputEvents.TriggerSwitchWeapon();
		}

		if (Input.IsActionJustPressed("aim") && !blocked)
		{
			_inputEvents.TriggerAim();
		}

		if (Input.IsActionJustReleased("aim"))
		{
			_inputEvents.ReleaseAim();
		}

		// Inventaire
		if (Edge(Actions.INTERACT))
		{
			_inputEvents.TriggerInteract();
		}

		if (Edge(Actions.WEAPON_SLOT_1))
		{
			_inputEvents.TriggerWeaponSlot(0);
		}

		if (Edge(Actions.WEAPON_SLOT_2))
		{
			_inputEvents.TriggerWeaponSlot(1);
		}

		if (Edge(Actions.HOLSTER))
		{
			_inputEvents.TriggerWeaponSlot(-1);
		}

		if (Edge(Actions.WEAPON_NEXT)) _inputEvents.TriggerSwitchWeaponUp();
		if (Edge(Actions.WEAPON_PREV)) _inputEvents.TriggerSwitchWeaponDown();

		if (Edge(Actions.INVENTORY) && !AirborneLock)
		{
			_inputEvents.TriggerInventoryToggle();
		}
	}

	/// <summary>Actions à appui simple qu'on peut attribuer à la molette (un cran ne se maintient pas : tirer, viser, courir… en sont exclus).</summary>
	public static readonly string[] WheelActions =
	{
		Actions.WEAPON_NEXT, Actions.WEAPON_PREV, Actions.WEAPON_SLOT_1, Actions.WEAPON_SLOT_2, Actions.HOLSTER, Actions.RELOAD, Actions.INTERACT, Actions.INVENTORY,
	};

	public static bool IsWheel(MouseButton b) => b is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight;

	/// <summary>L'action est-elle attribuée à un cran de molette ? Elle est alors déclenchée par l'évènement de la molette, pas par la lecture de chaque image.</summary>
	private static bool WheelBound(string action)
	{
		foreach (var ev in InputMap.ActionGetEvents(action))
			if (ev is InputEventMouseButton mb && IsWheel(mb.ButtonIndex)) return true;
		return false;
	}

	/// <summary>Appui d'une action, lu à chaque image ; une action posée sur la molette passe par <see cref="FireEdge"/> (jamais deux fois pour un cran).</summary>
	private static bool Edge(string action) => !WheelBound(action) && Input.IsActionJustPressed(action);

	/// <summary>Un cran de molette attribué à une action à appui simple.</summary>
	private void FireEdge(string action)
	{
		switch (action)
		{
			case Actions.WEAPON_NEXT: _inputEvents.TriggerSwitchWeaponUp(); break;
			case Actions.WEAPON_PREV: _inputEvents.TriggerSwitchWeaponDown(); break;
			case Actions.WEAPON_SLOT_1: _inputEvents.TriggerWeaponSlot(0); break;
			case Actions.WEAPON_SLOT_2: _inputEvents.TriggerWeaponSlot(1); break;
			case Actions.HOLSTER: _inputEvents.TriggerWeaponSlot(-1); break;
			case Actions.RELOAD: _inputEvents.TriggerReload(); break;
			case Actions.INTERACT: _inputEvents.TriggerInteract(); break;
			case Actions.INVENTORY: if (!AirborneLock) _inputEvents.TriggerInventoryToggle(); break;
		}
	}

	public void CaptureMouse()
	{
		_logManager.Info("[InputManager] CaptureMouse appelé");
		_logManager.Debug($"[InputManager] État de la souris avant capture : {Input.MouseMode}");
		Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	public void ReleaseMouse()
	{
		_logManager.Info("[InputManager] ReleaseMouse appelé");
		_logManager.Debug($"[InputManager] État de la souris avant libération : {Input.MouseMode}");
		Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	public InputEvents GetInputEvents()
	{
		return _inputEvents;
	}

	public void InitializeInputMap()
	{
		// Supprimer toutes les actions existantes
		foreach (var action in typeof(Actions).GetFields())
		{
			string actionName = action.GetValue(null).ToString();
			if (InputMap.HasAction(actionName))
			{
				InputMap.ActionEraseEvents(actionName);
			}
		}

		// Créer le dictionnaire des touches par défaut
		_defaultBindings = new Dictionary<string, InputEvent>
		{
			{ Actions.MOVE_FORWARD, new InputEventKey { Keycode = Key.Z } },
			{ Actions.MOVE_BACK, new InputEventKey { Keycode = Key.S } },
			{ Actions.MOVE_LEFT, new InputEventKey { Keycode = Key.Q } },
			{ Actions.MOVE_RIGHT, new InputEventKey { Keycode = Key.D } },
			{ Actions.JUMP, new InputEventKey { Keycode = Key.Space } },
			{ Actions.SPRINT, new InputEventKey { Keycode = Key.Shift } },
			{ Actions.CROUCH, new InputEventKey { Keycode = Key.Ctrl } },
			{ Actions.SLIDE, new InputEventKey { Keycode = Key.C } },
			{ Actions.SHOOT, new InputEventMouseButton { ButtonIndex = MouseButton.Left } },
			{ Actions.AIM, new InputEventMouseButton { ButtonIndex = MouseButton.Right } },
			{ Actions.RELOAD, new InputEventKey { Keycode = Key.R } },
			{ Actions.SWITCH_WEAPON, new InputEventKey() },      // plus de touche par défaut (la molette et 1 / 2 changent d'arme) : A sert à la tactique des légendes
			// légendes : mêmes touches physiques que les jeux du genre en AZERTY (tactique A, ultime W)
			{ Actions.TACTICAL, new InputEventKey { Keycode = Key.A } },
			{ Actions.ULTIMATE, new InputEventKey { Keycode = Key.W } },
			{ Actions.UI_CANCEL, new InputEventKey { Keycode = Key.Escape } },
			{ Actions.DEBUG_F1, new InputEventKey { Keycode = Key.F1 } },
			{ Actions.INGAME_MENU_F2, new InputEventKey { Keycode = Key.F2 } },
			{ Actions.INTERACT, new InputEventKey { Keycode = Key.E } },
			// Touches physiques : la rangée de chiffres fonctionne en AZERTY sans Maj
			{ Actions.WEAPON_SLOT_1, new InputEventKey { PhysicalKeycode = Key.Key1 } },
			{ Actions.WEAPON_SLOT_2, new InputEventKey { PhysicalKeycode = Key.Key2 } },
			{ Actions.HOLSTER, new InputEventKey { PhysicalKeycode = Key.Key3 } },
			{ Actions.INVENTORY, new InputEventKey { Keycode = Key.Tab } },
			{ Actions.WEAPON_NEXT, new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp } },
			{ Actions.WEAPON_PREV, new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown } },
			{ Actions.USE_HEAL, new InputEventKey { PhysicalKeycode = Key.Key4 } },
			{ Actions.USE_SHIELD, new InputEventKey { PhysicalKeycode = Key.Key5 } },
			{ Actions.USE_BOTH, new InputEventKey { PhysicalKeycode = Key.Key6 } },
			{ Actions.DROP_SHIELD, new InputEventKey() },      // aucune touche par défaut : on jette le bouclier en le glissant hors de l'inventaire (une touche reste possible dans les réglages)
			{ Actions.GRENADE_MENU, new InputEventKey { Keycode = Key.G } },
			{ Actions.PING, new InputEventMouseButton { ButtonIndex = MouseButton.Middle } },
			{ Actions.THROW_GRENADE, new InputEventKey { Keycode = Key.F } },
			{ Actions.NEXT_GRENADE, new InputEventKey { Keycode = Key.V } },
			{ Actions.DROP_BOMB, new InputEventKey { Keycode = Key.X } }
		};

		// Ajouter toutes les actions
		foreach (var binding in _defaultBindings)
		{
			if (!InputMap.HasAction(binding.Key))
			{
				InputMap.AddAction(binding.Key);
			}
			InputMap.ActionAddEvent(binding.Key, binding.Value);
		}

		// touches choisies par le joueur dans les réglages : elles remplacent celles par défaut
		foreach (var custom in Openesport.Utils.GameSettings.KeyOverrides)
		{
			var ev = Openesport.Utils.GameSettings.Decode(custom.Value);
			if (ev == null || !InputMap.HasAction(custom.Key)) continue;
			InputMap.ActionEraseEvents(custom.Key);
			bool unbound = ev is InputEventKey k && k.Keycode == Key.None && k.PhysicalKeycode == Key.None;
			if (!unbound) InputMap.ActionAddEvent(custom.Key, ev);
		}
	}

	public bool IsActionPressed(string action)
	{
		if (IsInGameMenu && action != Actions.UI_CANCEL)
		{
			return false;
		}
		return Input.IsActionPressed(action);
	}

	public bool IsActionJustPressed(string action)
	{
		if (IsInGameMenu && action != Actions.UI_CANCEL)
		{
			return false;
		}
		return Input.IsActionJustPressed(action);
	}

	public void SetKeyBinding(string actionName, InputEvent newInput)
	{
		if (_defaultBindings.ContainsKey(actionName))
		{
			InputMap.ActionEraseEvents(actionName);
			InputMap.ActionAddEvent(actionName, newInput);
		}
	}

	public KeyValuePair<string, InputEvent>? GetKeyBinding(string actionName)
	{
		if (_defaultBindings.TryGetValue(actionName, out var binding))
		{
			return new KeyValuePair<string, InputEvent>(actionName, binding);
		}
		return null;
	}

	public Dictionary<string, InputEvent> GetAllBindings()
	{
		return _defaultBindings;
	}

	public string GetInputDisplayName(InputEvent inputEvent)
	{
		if (inputEvent is InputEventKey keyEvent)
		{
			return (keyEvent.Keycode != Key.None ? keyEvent.Keycode : keyEvent.PhysicalKeycode).ToString();
		}
		else if (inputEvent is InputEventMouseButton mouseButton)
		{
			return $"Mouse {mouseButton.ButtonIndex}";
		}
		return "Unknown";
	}

	public void ResetToDefaults()
	{
		foreach (var binding in _defaultBindings)
		{
			InputMap.ActionEraseEvents(binding.Key);
			InputMap.ActionAddEvent(binding.Key, binding.Value);
		}
	}

	public override void _ExitTree()
	{
		// Se désabonner du signal quand le nœud est supprimé
		if (_gameManager != null)
		{
			_gameManager.GameStateChanged -= OnGameStateChanged;
		}
	}
} 
