using System;
using System.Collections.Generic;
using Godot;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Sons générés (projet sound-generator, bouton « Envoyer au jeu ») : chaque son a un identifiant (« tir_ak », « halden_dome_forme »…)
	/// et son fichier <c>res://assets/sounds/generated/&lt;id&gt;.mp3</c> (ou .ogg / .wav). Le jeu appelle les sons par identifiant à chaque
	/// événement ; tant que le fichier n'existe pas, rien n'est joué et l'appelant garde son ancien son (ou le silence).
	/// Variantes : &lt;id&gt;_1, &lt;id&gt;_2… sont jouées au hasard si elles existent.
	/// </summary>
	public static class SoundBank
	{
		public const string Dir = "res://assets/sounds/generated/";
		private static readonly string[] Extensions = { ".ogg", ".mp3", ".wav" };
		private static readonly Dictionary<string, AudioStream[]> Cache = new();
		private static readonly Random Rng = new();

		/// <summary>Sons qui tournent en boucle tant que l'événement dure (le jeu les arrête lui-même).</summary>
		private static readonly HashSet<string> Loops = new()
		{
			"vie_basse", "ramper", "reanimation_boucle", "incendiaire_feu", "vesper_phase_boucle", "vesper_phase_autres", "vesper_faille_pose",
			"vesper_faille_boucle", "halden_dome_boucle", "halden_dome_faible", "kestrel_fumi_boucle", "tether_grappin_vol", "tether_grappin_tire",
			"solace_drone_vol", "solace_drone_soin", "zone_bord", "zone_dedans", "bombe_pose", "bombe_tictac", "bombe_desamorcage", "vehicule_ralenti",
			"zone_capture", "nager", "vent_altitude", "ambiance_desert", "ambiance_base", "ambiance_aeroport", "ambiance_interieur", "musique_menu", "musique_lobby",
		};

		/// <summary>Sons très forts, entendus de très loin (explosions, obus).</summary>
		private static readonly HashSet<string> Loud = new()
		{
			"explosion_frag", "explosion_collante", "explosion_flash", "halden_frappe_impact", "kestrel_barrage_impact", "bombe_explosion", "vehicule_detruit", "halden_dome_forme",
		};

		/// <summary>
		/// Sons que le jeu avait déjà (pas à générer ; chemins écrits en entier pour que select_export.py les mette dans l'export) : joués quand aucun son généré ne les remplace.
		/// Les tirs viennent des animations fps-hands, qui ne servent qu'à ses propres tirs : ici ils servent aussi aux tirs des autres.
		/// </summary>
		private static readonly Dictionary<string, string[]> Existing = new()
		{
			["tir_c19"] = new[] { "res://addons/fps-hands/fps-c19/resources/sounds/fire.wav" },
			["tir_smg45"] = new[] { "res://addons/fps-hands/fps-smg45/resources/sounds/fire.wav" },
			["tir_ak"] = new[] { "res://addons/fps-hands/fps-ak/reasources/sounds/fire.wav" },
			["tir_lmg63"] = new[] { "res://addons/fps-hands/fps-lmg63/resources/sounds/fire.wav" },
			["tir_canon_scie"] = new[] { "res://addons/fps-hands/fps-sawnoff/resources/sounds/fire.wav" },
			["couteau_vide"] = new[] { "res://addons/fps-hands/fps-knife/resources/sounds/fire.wav" },
			["bouclier_ennemi_casse"] = new[] { "res://assets/sounds/shield/shield_break8.mp3" },
			["pas_terre"] = new[] { "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_1.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_2.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_3.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_4.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_5.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_6.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_7.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_8.wav" },
			["pas_herbe"] = new[] { "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_1.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_2.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_3.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_4.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_5.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_6.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_7.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepdirt_8.wav" },
			["pas_pierre"] = new[] { "res://addons/character-controller/example/main/jute-dh-steps/stepstone_1.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepstone_2.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepstone_3.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepstone_4.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepstone_5.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepstone_6.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepstone_7.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepstone_8.wav" },
			["pas_bois"] = new[] { "res://addons/character-controller/example/main/jute-dh-steps/stepwood_1.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepwood_2.wav" },
			["pas_eau"] = new[] { "res://addons/character-controller/example/main/jute-dh-steps/stepwater_1.wav", "res://addons/character-controller/example/main/jute-dh-steps/stepwater_2.wav" },
		};

		/// <summary>Le fichier de ce son est-il dans le jeu ?</summary>
		public static bool Has(string id) => !string.IsNullOrEmpty(id) && Streams(id).Length > 0;

		private static AudioStream[] Streams(string id)
		{
			if (Cache.TryGetValue(id, out var cached)) return cached;
			var list = new List<AudioStream>();
			var main = Load(id);
			if (main != null) list.Add(main);
			for (int i = 1; i <= 8; i++)
			{
				var v = Load($"{id}_{i}");
				if (v == null) break;
				list.Add(v);
			}
			if (list.Count == 0 && Existing.TryGetValue(id, out var paths))
				foreach (var path in paths)
					if (ResourceLoader.Exists(path)) list.Add(GD.Load<AudioStream>(path));
			if (Loops.Contains(id))
				for (int i = 0; i < list.Count; i++) list[i] = Looped(list[i]);
			return Cache[id] = list.ToArray();
		}

		private static AudioStream Load(string name)
		{
			foreach (var ext in Extensions)
			{
				string path = Dir + name + ext;
				if (ResourceLoader.Exists(path)) return GD.Load<AudioStream>(path);
			}
			return null;
		}

		private static AudioStream Looped(AudioStream s)
		{
			if (s is AudioStreamMP3 mp3) { mp3 = (AudioStreamMP3)mp3.Duplicate(); mp3.Loop = true; return mp3; }
			if (s is AudioStreamOggVorbis ogg) { ogg = (AudioStreamOggVorbis)ogg.Duplicate(); ogg.Loop = true; return ogg; }
			if (s is AudioStreamWav wav) { wav = (AudioStreamWav)wav.Duplicate(); wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward; wav.LoopEnd = (int)(wav.GetLength() * wav.MixRate); return wav; }
			return s;
		}

		private static string BusOf(string id) => id.StartsWith("musique_") || id == "victoire" || id == "defaite" ? AudioSettings.MusicBus : AudioSettings.EffectsBus;

		/// <summary>Distance au-delà de laquelle on n'entend plus rien, et « taille » du son (plus grand = plus fort de loin).</summary>
		private static (float max, float unit) Range(string id)
		{
			if (id.StartsWith("tir_")) return (700f, 18f);   // un coup de feu s'entend de très loin
			if (Loud.Contains(id)) return (340f, 26f);
			if (id.StartsWith("vehicule_") || id.StartsWith("halden_frappe") || id.StartsWith("kestrel_barrage") || id.StartsWith("solace_capsule")) return (160f, 16f);
			return (55f, 8f);
		}

		/// <summary>
		/// Joue le son <paramref name="id"/> une fois : à la position <paramref name="at"/> (entendu selon la distance), ou partout si null
		/// (interface, sons du joueur lui-même). Faux si le son n'est pas dans le jeu.
		/// </summary>
		public static bool Play(Node parent, string id, Vector3? at = null, float volumeDb = 0f, float pitchJitter = 0.05f)
		{
			if (parent == null || !GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree()) return false;
			var list = Streams(id);
			if (list.Length == 0) return false;
			var stream = list[Rng.Next(list.Length)];
			float pitch = 1f + ((float)Rng.NextDouble() * 2f - 1f) * pitchJitter;
			Node player;
			if (at.HasValue)
			{
				var (max, unit) = Range(id);
				var p = new AudioStreamPlayer3D { Stream = stream, VolumeDb = volumeDb, MaxDistance = max, UnitSize = unit, PitchScale = pitch, Bus = BusOf(id),
					AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
				parent.AddChild(p);
				p.GlobalPosition = at.Value;
				p.Finished += p.QueueFree;
				float dist = DistanceToListener(p);
				Distant(p, id, dist);
				// le son voyage à 343 m/s : un tir lointain arrive après l'éclair du canon
				float delay = Mathf.Min(dist / 343f, 2f);
				if (delay > 0.03f) p.GetTree().CreateTimer(delay).Timeout += () => { if (GodotObject.IsInstanceValid(p)) p.Play(); };
				else p.Play();
				player = p;
			}
			else
			{
				var p = new AudioStreamPlayer { Stream = stream, VolumeDb = volumeDb, PitchScale = pitch, Bus = BusOf(id) };
				parent.AddChild(p);
				p.Finished += p.QueueFree;
				p.Play();
				player = p;
			}
			return player != null;
		}

		/// <summary>
		/// Étouffement selon la vraie distance : net jusqu'à 40 m, puis les aigus partent peu à peu (très sourd vers 500 m).
		/// Un coup de feu lointain garde ainsi le même son, pas besoin d'un son « lointain » séparé.
		/// </summary>
		private static void Distant(AudioStreamPlayer3D p, string id, float dist)
		{
			if (!id.StartsWith("tir_") && !Loud.Contains(id)) return;
			float t = Mathf.Clamp((dist - 40f) / 460f, 0f, 1f);
			p.AttenuationFilterCutoffHz = Mathf.Lerp(12000f, 1500f, Mathf.Sqrt(t));
			p.AttenuationFilterDb = t <= 0f ? 0f : -24f;   // 0 = aucun filtre (de près, le son est net)
		}

		private static float DistanceToListener(Node3D n)
		{
			var cam = n.GetViewport()?.GetCamera3D();
			return cam == null ? 0f : cam.GlobalPosition.DistanceTo(n.GlobalPosition);
		}

		/// <summary>
		/// Lance une boucle (feu, dôme, zone…) : un lecteur enfant de <paramref name="parent"/>, placé à <paramref name="at"/> s'il est donné
		/// (sinon entendu partout). Le retirer (<see cref="Stop"/>, ou en supprimant le parent) arrête le son. Null si le son n'est pas dans le jeu.
		/// </summary>
		public static Node StartLoop(Node parent, string id, Vector3? at = null, float volumeDb = 0f)
		{
			if (parent == null || !GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree()) return null;
			var list = Streams(id);
			if (list.Length == 0) return null;
			var stream = list[Rng.Next(list.Length)];
			if (at.HasValue)
			{
				var (max, unit) = Range(id);
				var p = new AudioStreamPlayer3D { Name = "Son_" + id, Stream = stream, VolumeDb = volumeDb, MaxDistance = max, UnitSize = unit, Bus = BusOf(id), Autoplay = true,
					AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
				parent.AddChild(p);
				p.GlobalPosition = at.Value;
				return p;
			}
			var q = new AudioStreamPlayer { Name = "Son_" + id, Stream = stream, VolumeDb = volumeDb, Bus = BusOf(id), Autoplay = true };
			parent.AddChild(q);
			return q;
		}

		/// <summary>Arrête une boucle lancée par <see cref="StartLoop"/>.</summary>
		public static void Stop(ref Node loop)
		{
			if (loop != null && GodotObject.IsInstanceValid(loop)) loop.QueueFree();
			loop = null;
		}

		/// <summary>Une boucle qui tourne tant que <paramref name="on"/> est vrai : lancée, puis arrêtée quand la condition tombe.</summary>
		public static void Keep(ref Node loop, bool on, Node parent, string id, Vector3? at = null, float volumeDb = 0f)
		{
			bool running = loop != null && GodotObject.IsInstanceValid(loop);
			if (on && !running) loop = StartLoop(parent, id, at, volumeDb);
			else if (!on && running) Stop(ref loop);
		}

		/// <summary>Son d'interface joué depuis n'importe où (menus, réseau) : sur la racine de la scène.</summary>
		public static bool PlayUi(string id, float volumeDb = 0f) => Play((Engine.GetMainLoop() as SceneTree)?.Root, id, null, volumeDb, 0f);

		/// <summary>
		/// Sons d'interface sur tous les boutons du jeu (survol, clic, retour) : branchés sur chaque bouton qui apparaît.
		/// Sans fichier « ui_clic » ou « ui_survol », rien ne change.
		/// </summary>
		public static void HookButtons(SceneTree tree)
		{
			if (tree == null || _buttonsHooked) return;
			_buttonsHooked = true;
			tree.NodeAdded += node =>
			{
				if (node is not BaseButton b) return;
				b.MouseEntered += () => { if (!b.Disabled) Play(b, "ui_survol", null, -6f, 0f); };
				b.Pressed += () => Play(b.GetTree()?.Root, IsBack(b) ? "ui_retour" : "ui_clic", null, -3f, 0f);
			};
		}

		private static bool _buttonsHooked;

		private static bool IsBack(BaseButton b) => b is Button btn && btn.Text != null && (btn.Text.StartsWith(I18n.T("Retour")) || btn.Text.StartsWith(I18n.T("Annuler")));
	}
}
