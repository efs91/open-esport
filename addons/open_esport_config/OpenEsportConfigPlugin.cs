#if TOOLS
using System;
using System.Runtime.Loader;
using Godot;

namespace Openesport.EditorTools
{
	/// <summary>
	/// Panneau de configuration du jeu, dans l'éditeur Godot (onglet « Open Esport » à côté de 2D, 3D, Script) :
	/// les réglages de jeu (armes, soins, boucliers, déplacement, butin, bots…), les zones du battle royale avec aperçu, et les objets.
	/// Tout ce qui est réglable passe par là : aucun fichier à éditer à la main.
	/// <para>
	/// Recompiler le C# éditeur ouvert recharge le code : les boutons du panneau (branchés sur des fonctions anonymes) perdraient leur action
	/// (« delegate_handle is null… Method not found »). Le panneau est donc détruit juste avant le rechargement et reconstruit juste après.
	/// </para>
	/// </summary>
	[Tool]
	public partial class OpenEsportConfigPlugin : EditorPlugin
	{
		private ConfigPanel _panel;
		/// <summary>Notre onglet est-il l'écran affiché ? (champ simple : Godot le conserve au rechargement du code)</summary>
		private bool _shown;
		/// <summary>Faux après chaque rechargement du code (les champs statiques repartent de zéro) : le panneau est alors à reconstruire.</summary>
		private static bool s_built;
		private MainScreenChangedEventHandler _onScreen;
		private Action<AssemblyLoadContext> _onUnloading;

		public override bool _HasMainScreen() => true;
		public override string _GetPluginName() => "Open Esport";
		public override Texture2D _GetPluginIcon() => EditorInterface.Singleton.GetEditorTheme().GetIcon("Tools", "EditorIcons");

		public override void _EnterTree()
		{
			SetProcess(true);      // explicite : _Process doit tourner pour reconstruire le panneau après un rechargement du code
			Build("ouverture");
		}

		/// <summary>Après un rechargement du code, l'éditeur ne rappelle pas _EnterTree : on reconstruit au premier passage.</summary>
		public override void _Process(double delta)
		{
			if (!s_built) Build("code recompilé");
		}

		public override void _ExitTree()
		{
			TearDown();
			s_built = false;
		}

		public override void _MakeVisible(bool visible)
		{
			_shown = visible;
			if (_panel != null && IsInstanceValid(_panel)) _panel.Visible = visible;
		}

		private void Build(string why)
		{
			TearDown();
			_panel = new ConfigPanel { Name = "OpenEsportPanel" };
			var screen = EditorInterface.Singleton.GetEditorMainScreen();
			screen.AddChild(_panel);
			_panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			_panel.Visible = _shown;
			// l'éditeur annonce l'écran affiché (2D, 3D, Script, Open Esport…) : on n'est visible que sur notre onglet, jamais à côté de la vue 3D
			_onScreen = name => _MakeVisible(name == _GetPluginName());
			MainScreenChanged += _onScreen;
			// juste avant un rechargement du code : on retire le panneau et nos branchements, qui viennent de l'ancien code
			_onUnloading = _ => { if (IsInstanceValid(this)) { TearDown(); GD.Print("[Open Esport] rechargement du code : panneau retiré"); } };
			AssemblyLoadContext.GetLoadContext(typeof(OpenEsportConfigPlugin).Assembly)!.Unloading += _onUnloading;
			s_built = true;
			GD.Print($"[Open Esport] panneau construit ({why})");
		}

		private void TearDown()
		{
			if (_onUnloading != null) { AssemblyLoadContext.GetLoadContext(typeof(OpenEsportConfigPlugin).Assembly)!.Unloading -= _onUnloading; _onUnloading = null; }
			if (_onScreen != null) { MainScreenChanged -= _onScreen; _onScreen = null; }
			if (_panel != null && IsInstanceValid(_panel)) _panel.QueueFree();
			_panel = null;
		}
	}
}
#endif
