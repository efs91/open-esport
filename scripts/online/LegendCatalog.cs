using Godot;
using OpenEsport.Core;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Ce que le jeu affiche d'une légende : rôle, histoire en une phrase, capacités (nom et effet), modèle 3D et couleur.
	/// Les règles et les chiffres sont dans <see cref="Legends"/> (réglables dans l'onglet Réglages du panneau Open Esport) : les textes les reprennent.
	/// Un modèle par légende (assets/legends/&lt;clé&gt;/&lt;clé&gt;.glb, un seul matériau) : un skin sera une autre texture du même modèle.
	/// </summary>
	public static class LegendCatalog
	{
		public sealed class Info
		{
			public LegendId Id;
			public string Name, Role, Bio, TacticalName, TacticalText, UltimateName, UltimateText, PassiveName, PassiveText;
			public Color Color;
			public string ModelPath;
		}

		public static string ModelPath(LegendId id) { var d = Legends.Get(id); return d == null ? null : $"res://assets/legends/{d.Key}/{d.Key}.glb"; }
		/// <summary>Les bras de la légende posés sur le squelette des armes FPS (même os et mêmes matrices de liaison que fps_arms.glb).</summary>
		public static string FpsArmsPath(LegendId id) { var d = Legends.Get(id); return d == null ? null : $"res://assets/legends/{d.Key}/{d.Key}_fps_arms.glb"; }

		private static string N(float v) => v.ToString(v == Mathf.Floor(v) ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture);

		public static Info Get(LegendId id)
		{
			var d = Legends.Get(id);
			if (d == null) return null;
			var i = new Info { Id = id, Name = d.Name, Color = new Color((d.Color >> 16 & 255) / 255f, (d.Color >> 8 & 255) / 255f, (d.Color & 255) / 255f), ModelPath = ModelPath(id) };
			float F(string k) => Legends.F(k);
			switch (id)
			{
				case LegendId.Vesper:
					i.Role = I18n.T("Éclaireuse du vide");
					i.Bio = I18n.T("Elle a appris à marcher entre deux instants : là où les autres voient un mur, elle voit un passage.");
					i.TacticalName = I18n.T("Pas du vide");
					i.TacticalText = I18n.T("Disparaît dans le vide {0} s : intouchable et plus rapide, mais sans pouvoir tirer. Recharge {1} s.", N(F("legend.vesper.phaseDuration")), N(F("legend.vesper.phaseCooldown")));
					i.UltimateName = I18n.T("Faille");
					i.UltimateText = I18n.T("Ouvre une faille là où elle se trouve, court jusqu'à {0} m, puis la referme (touche de l'ultime) : tout le monde peut l'emprunter dans les deux sens pendant {1} s.", N(F("legend.vesper.riftDistance")), N(F("legend.vesper.riftDuration")));
					break;
				case LegendId.Halden:
					i.Role = I18n.T("Rempart");
					i.Bio = I18n.T("Ancien ingénieur de chantier, il pose un abri n'importe où et sait quand appeler l'artillerie.");
					i.PassiveName = I18n.T("Abri de relève");
					i.PassiveText = I18n.T("Dans son dôme, il réanime {0} % plus vite.", N(Mathf.Round((1f - F("legend.halden.domeReviveTime")) * 100f)));
					i.TacticalName = I18n.T("Dôme");
					i.TacticalText = I18n.T("Lance un dôme de {0} m de rayon qui arrête les balles dans les deux sens pendant {1} s. Recharge {2} s.", N(F("legend.halden.domeRadius")), N(F("legend.halden.domeDuration")), N(F("legend.halden.domeCooldown")));
					i.UltimateName = I18n.T("Frappe d'obus");
					i.UltimateText = I18n.T("Lance une balise : {0} obus pleuvent sur {1} m de rayon pendant {2} s.", N(F("legend.halden.strikeShells")), N(F("legend.halden.strikeRadius")), N(F("legend.halden.strikeDuration")));
					break;
				case LegendId.Kestrel:
					i.Role = I18n.T("Artilleuse");
					i.Bio = I18n.T("Elle couvre les siens d'un écran de fumée, puis fait avancer un mur d'obus devant eux.");
					i.TacticalName = I18n.T("Lance-fumigènes");
					i.TacticalText = I18n.T("Tire une grenade fumigène qui crée un mur de fumée pendant {0} s. {1} charges, recharge {2} s.", N(F("legend.kestrel.smokeDuration")), N(F("legend.kestrel.smokeCharges")), N(F("legend.kestrel.smokeCooldown")));
					i.UltimateName = I18n.T("Feu roulant");
					i.UltimateText = I18n.T("Lance une balise : des rangs d'obus avancent sur {0} m, sur une bande de {1} m de large.", N(F("legend.kestrel.barrageLength")), N(F("legend.kestrel.barrageWidth")));
					break;
				case LegendId.Tether:
					i.Role = I18n.T("Robot éclaireur");
					i.Bio = I18n.T("Un robot de chantier qui a appris à grimper partout, et qui tend des câbles pour que ses amis le suivent.");
					i.TacticalName = I18n.T("Grappin");
					i.TacticalText = I18n.T("Lance un crochet qui s'accroche jusqu'à {0} m. Regardez le point : la corde vous tire ; regardez ailleurs : vous vous balancez. Sautez juste après l'accroche pour plus d'élan ; accroupissez-vous ou tirez pour lâcher. Recharge {1} à {2} s selon la longueur de corde.", N(F("legend.tether.grappleRange")), N(F("legend.tether.grappleCooldownMin")), N(F("legend.tether.grappleCooldownMax")));
					i.UltimateName = I18n.T("Canon à tyrolienne");
					i.UltimateText = I18n.T("Sort le canon : un aperçu montre où le câble s'accroche (jusqu'à {0} m) ; tirez pour le poser. Utilisable par tous pendant {1} s.", N(F("legend.tether.zipRange")), N(F("legend.tether.zipDuration")));
					break;
				case LegendId.Solace:
					i.Role = I18n.T("Médecin de terrain");
					i.Bio = I18n.T("Elle ne laisse personne derrière : relève sous protection, soins en continu, ravitaillement du ciel.");
					i.PassiveName = I18n.T("Relève protégée");
					i.PassiveText = I18n.T("Réanime plus vite, toute seule une fois lancée (E), derrière un mur de protection.");
					i.TacticalName = I18n.T("Drone de soin");
					i.TacticalText = I18n.T("Envoie un drone sur le coéquipier visé (sinon sur vous) : il le suit et soigne de {0} PV/s les coéquipiers à moins de {1} m pendant {2} s. Recharge {3} s.", N(F("legend.solace.droneHeal")), N(F("legend.solace.droneRadius")), N(F("legend.solace.droneDuration")), N(F("legend.solace.droneCooldown")));
					i.UltimateName = I18n.T("Capsule de ravitaillement");
					i.UltimateText = I18n.T("Lance une balise : une capsule de soins, de boucliers et d'un sac arrive {0} s plus tard.", N(F("legend.solace.podDelay")));
					break;
			}
			return i;
		}
	}
}
