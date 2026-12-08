using Openesport.Utils;
using System;
using Godot;
using Openesport.Online;

namespace Openesport.Menus
{
	/// <summary>
	/// Base des écrans de connexion et de création de compte : même décor que le menu principal (image de fond, logo, titre), un formulaire au centre,
	/// un message d'état en dessous. Ils couvrent tout l'écran tant que le joueur n'est pas connecté.
	/// </summary>
	public abstract partial class AuthScreen : CanvasLayer
	{
		/// <summary>Appelé une fois le joueur connecté.</summary>
		public Action OnSuccess;

		protected VBoxContainer Form;
		protected Label Status;
		protected readonly System.Collections.Generic.List<Control> Inputs = new();

		protected AuthScreen() { Layer = 200; }

		protected abstract string Subtitle { get; }
		protected abstract void BuildForm();

		public override void _Ready()
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			var root = new Control { Theme = MenuStyle.SharedTheme };
			root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			MenuStyle.FitToScreen(root);      // tout tient à l'écran, quelle que soit la résolution
			AddChild(root);

			// le décor du menu principal : image de fond, voile sombre, logo et titre
			root.AddChild(MenuStyle.Backdrop());

			Form = new VBoxContainer { CustomMinimumSize = new Vector2(440, 0) };
			Form.AddThemeConstantOverride("separation", 8);
			_card = MenuStyle.Card(Form, margin: 22);
			root.AddChild(_card);
			root.Resized += Fit;
			_card.MinimumSizeChanged += () => CallDeferred(nameof(Fit));

			Form.AddChild(new TextureRect
			{
				Texture = GD.Load<Texture2D>("res://assets/textures/logo/logo_294x155.png"),
				CustomMinimumSize = new Vector2(0, 78), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
			});
			var title = new Label { Text = "Open Esport", HorizontalAlignment = HorizontalAlignment.Center };
			title.AddThemeFontSizeOverride("font_size", 38);
			Form.AddChild(title);
			var sub = new Label { Text = Subtitle, HorizontalAlignment = HorizontalAlignment.Center };
			sub.AddThemeFontSizeOverride("font_size", 20);
			Form.AddChild(sub);

			BuildForm();

			Status = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(440, 24) };
			Status.AddThemeFontSizeOverride("font_size", 16);
			Form.AddChild(Status);
			CallDeferred(nameof(Fit));
		}

		private PanelContainer _card;

		/// <summary>Centre la carte ; elle occupe au plus 84 % de la hauteur (réduite si le texte est long ou la fenêtre petite) et tient donc toujours en entier.</summary>
		private void Fit()
		{
			if (_card == null || !IsInstanceValid(_card) || !_card.IsInsideTree()) return;
			var screen = _card.GetParentAreaSize();
			var size = _card.GetCombinedMinimumSize();
			if (screen.Y <= 0 || size.Y <= 0) return;
			float scale = Mathf.Min(1f, Mathf.Min(screen.Y * 0.84f / size.Y, (screen.X - 24f) / size.X));
			_card.Size = size;
			_card.Scale = Vector2.One * scale;
			_card.Position = ((screen - size * scale) / 2f).Round();
		}

		protected LineEdit Field(string placeholder, bool secret = false, string text = "")
		{
			var e = new LineEdit { PlaceholderText = placeholder, Secret = secret, Text = text, CustomMinimumSize = new Vector2(0, 42) };
			e.AddThemeFontSizeOverride("font_size", 16);
			Form.AddChild(e);
			Inputs.Add(e);
			return e;
		}

		protected Button Action(string text, Action pressed, bool main = false)
		{
			var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, main ? 46 : 34), ThemeTypeVariation = main ? "MenuPrimary" : "Button", Flat = !main };
			if (!main)
			{
				// les actions secondaires sont de simples liens : un seul vrai bouton ressort
				b.AddThemeFontSizeOverride("font_size", 16);
				b.AddThemeColorOverride("font_color", MenuStyle.Muted);
				Tight(b);
			}
			b.Pressed += pressed;
			Form.AddChild(b);
			Inputs.Add(b);
			return b;
		}

		/// <summary>Bouton ou case sans cadre ni marges hautes (celles du thème le grossissent).</summary>
		protected static void Tight(Control c)
		{
			var style = new StyleBoxEmpty { ContentMarginTop = 4, ContentMarginBottom = 4 };
			foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) c.AddThemeStyleboxOverride(state, style);
		}

		protected void Say(string text, bool error = false)
		{
			Status.Text = text;
			Status.AddThemeColorOverride("font_color", error ? new Color(1f, 0.45f, 0.4f) : new Color(0.85f, 0.88f, 0.92f));
		}

		protected void Busy(bool busy, string text = "")
		{
			foreach (var i in Inputs) { if (i is Button b) b.Disabled = busy; else if (i is LineEdit l) l.Editable = !busy; }
			if (busy) Say(text);
		}

		protected void Done()
		{
			var done = OnSuccess;
			QueueFree();
			done?.Invoke();
		}
	}

	/// <summary>Première scène du jeu : identifiant et mot de passe, avec un lien vers la création de compte. Reprend tout seul la session mémorisée.</summary>
	public partial class LoginScreen : AuthScreen
	{
		private LineEdit _login, _password;
		private CheckBox _remember;
		private bool _resuming;

		protected override string Subtitle => I18n.T("Connexion");

		protected override void BuildForm()
		{
			_login = Field(I18n.T("Identifiant"), text: AccountClient.LastLogin);
			_password = Field(I18n.T("Mot de passe"), secret: true);
			_remember = new CheckBox { Text = I18n.T("Rester connecté sur cet ordinateur"), ButtonPressed = true };
			_remember.AddThemeFontSizeOverride("font_size", 16);
			_remember.AddThemeConstantOverride("h_separation", 8);
			Tight(_remember);
			Form.AddChild(_remember);
			Inputs.Add(_remember);
			_login.TextSubmitted += _ => _password.GrabFocus();
			_password.TextSubmitted += _ => Submit();
			Action(I18n.T("Se connecter"), Submit, main: true);
			Action(I18n.T("Pas encore de compte ? Créer un compte"), OpenRegister);
			Action(I18n.T("Quitter"), () => GetTree().Quit());
			// information sur la mesure d'audience (anonyme, désactivable)
			var notice = new Label { Text = I18n.T("Le jeu envoie des statistiques d'utilisation anonymes (aucun compte n'y est relié). Tu peux les désactiver dans les réglages des commandes."), AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.55f) };
			notice.AddThemeFontSizeOverride("font_size", 12);
			Form.AddChild(notice);
			CallDeferred(nameof(Start));
		}

		private async void Start()
		{
			// session mémorisée : on se reconnecte sans rien demander
			_resuming = true;
			Busy(true, I18n.T("Reconnexion…"));
			bool ok = false;
			try { ok = await AccountClient.ResumeAsync(); } catch (Exception e) { GD.PrintErr("[Compte] reprise de session : " + e.Message); }
			_resuming = false;
			if (!IsInstanceValid(this)) return;
			if (ok) { Done(); return; }
			Busy(false);
			Say("");
			(string.IsNullOrEmpty(_login.Text) ? _login : _password).GrabFocus();
		}

		private async void Submit()
		{
			if (_resuming) return;
			string login = _login.Text.Trim();
			if (login.Length == 0 || _password.Text.Length == 0) { Say(I18n.T("Entre ton identifiant et ton mot de passe."), true); return; }
			Busy(true, I18n.T("Connexion…"));
			string error = await AccountClient.LoginAsync(login, _password.Text, _remember.ButtonPressed);
			if (!IsInstanceValid(this)) return;
			if (error != null) { Busy(false); _password.Text = ""; Say(error, true); _password.GrabFocus(); return; }
			Done();
		}

		private void OpenRegister()
		{
			var register = new RegisterScreen { Name = "RegisterScreen" };
			register.OnSuccess = () => { var done = OnSuccess; QueueFree(); done?.Invoke(); };
			register.OnBack = () => Visible = true;
			Visible = false;
			GetTree().Root.AddChild(register);
		}
	}

	/// <summary>Création de compte : identifiant, mot de passe (deux fois). Une fois créé, le joueur est connecté.</summary>
	public partial class RegisterScreen : AuthScreen
	{
		public Action OnBack;
		private LineEdit _login, _password, _confirm;

		protected override string Subtitle => I18n.T("Créer un compte");

		protected override void BuildForm()
		{
			_login = Field(I18n.T("Identifiant (3 à 20 caractères : lettres, chiffres, _ et -)"));
			_password = Field(I18n.T("Mot de passe (8 caractères au moins)"), secret: true);
			_confirm = Field(I18n.T("Confirme le mot de passe"), secret: true);
			_login.TextSubmitted += _ => _password.GrabFocus();
			_password.TextSubmitted += _ => _confirm.GrabFocus();
			_confirm.TextSubmitted += _ => Submit();
			Action(I18n.T("Créer le compte"), Submit, main: true);
			Action(I18n.T("Retour à la connexion"), Back);
			CallDeferred(nameof(FocusLogin));
		}

		private void FocusLogin() => _login.GrabFocus();

		private async void Submit()
		{
			string login = _login.Text.Trim();
			if (login.Length < 3) { Say(I18n.T("L'identifiant doit faire au moins 3 caractères."), true); return; }
			if (_password.Text.Length < 8) { Say(I18n.T("Le mot de passe doit faire au moins 8 caractères."), true); return; }
			if (_password.Text != _confirm.Text) { Say(I18n.T("Les deux mots de passe ne sont pas identiques."), true); _confirm.GrabFocus(); return; }
			Busy(true, I18n.T("Création du compte…"));
			string error = await AccountClient.RegisterAsync(login, _password.Text);
			if (!IsInstanceValid(this)) return;
			if (error != null) { Busy(false); Say(error, true); return; }
			Done();
		}

		private void Back()
		{
			var back = OnBack;
			QueueFree();
			back?.Invoke();
		}
	}
}
