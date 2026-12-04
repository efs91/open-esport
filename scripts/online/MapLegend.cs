using System.Collections.Generic;
using Godot;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>Une ligne de la légende de la grande carte : un symbole (forme, couleur) et ce qu'il désigne.</summary>
	public struct LegendEntry
	{
		public enum Shape { Disc, Ring, Square, Frame, Area, Line, Dashed, Arrow, Diamond, Letter, Triangle, Stairs }
		public Shape Kind;
		public Color Color, Color2;
		public string Text, Glyph;
		public LegendEntry(Shape kind, Color color, string text, Color? color2 = null, string glyph = null)
		{ Kind = kind; Color = color; Text = text; Color2 = color2 ?? color; Glyph = glyph; }
	}

	/// <summary>Légendes des dessins de carte (assets/maps/*.png, faits par tools/map/gen_*.py) : les symboles et couleurs repris de ces scripts.</summary>
	public static class MapLegend
	{
		private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
		private static readonly Color Blue = C(90, 150, 255), Red = C(255, 96, 82);

		/// <summary>Les symboles propres au dessin de la carte <paramref name="map"/> (nom du fichier sans extension).</summary>
		public static List<LegendEntry> For(string map)
		{
			var l = new List<LegendEntry>();
			void A(LegendEntry.Shape s, Color c, string t, Color? c2 = null, string g = null) => l.Add(new LegendEntry(s, c, I18n.T(t), c2, g));
			switch (map)
			{
				case "frontiere01":
					A(LegendEntry.Shape.Letter, C(90, 160, 255), "Zone bâtie (A, B, C) : armes et objets", null, "A");
					A(LegendEntry.Shape.Square, C(28, 30, 36), "Bâtiment");
					A(LegendEntry.Shape.Ring, C(255, 70, 60), "Passage : col, tunnel, ravin");
					A(LegendEntry.Shape.Line, C(240, 232, 210), "Route");
					A(LegendEntry.Shape.Line, C(205, 180, 130), "Sentier");
					A(LegendEntry.Shape.Area, C(132, 120, 108), "Relief, rochers");
					break;
				case "frontierev3":
					A(LegendEntry.Shape.Area, C(126, 166, 150), "Secteur : Orion, Delta, Massif central, Citadelle, Nama");
					A(LegendEntry.Shape.Square, C(33, 36, 43), "Bâtiment");
					A(LegendEntry.Shape.Line, C(189, 168, 128), "Chemin");
					A(LegendEntry.Shape.Line, C(158, 102, 56), "Pont");
					A(LegendEntry.Shape.Area, C(41, 77, 102), "Ravin : chute mortelle");
					A(LegendEntry.Shape.Area, C(128, 120, 110), "Falaises, rochers");
					break;
				case "relais":
					A(LegendEntry.Shape.Area, C(92, 96, 106), "Sol : rez-de-chaussée");
					A(LegendEntry.Shape.Area, C(58, 110, 190), "Étage 1");
					A(LegendEntry.Shape.Area, C(130, 70, 200), "Étage 2");
					A(LegendEntry.Shape.Stairs, C(200, 200, 210), "Escalier");
					A(LegendEntry.Shape.Disc, C(255, 150, 40), "Tremplin (le trait : où il envoie)");
					A(LegendEntry.Shape.Ring, C(191, 89, 255), "Téléporteur (même couleur : reliés)", C(77, 191, 255));
					A(LegendEntry.Shape.Square, C(255, 70, 60), "Arme lourde : sniper, LMG-63");
					A(LegendEntry.Shape.Square, C(190, 90, 255), "Arme : AK, SMG, fusil, pistolet");
					A(LegendEntry.Shape.Square, C(90, 230, 110), "Soin");
					A(LegendEntry.Shape.Square, C(90, 170, 255), "Bouclier");
					break;
				case "controle":
					A(LegendEntry.Shape.Letter, Colors.White, "Relais à tenir (A à E)", null, "A");
					A(LegendEntry.Shape.Square, Blue, "Apparition : équipe bleue");
					A(LegendEntry.Shape.Square, Red, "Apparition : équipe rouge");
					A(LegendEntry.Shape.Area, C(150, 150, 150), "Route");
					A(LegendEntry.Shape.Area, C(70, 76, 86), "Rivière");
					A(LegendEntry.Shape.Area, C(100, 112, 122), "Abri, rocher");
					A(LegendEntry.Shape.Triangle, C(90, 153, 255), "Hover de votre équipe");
					A(LegendEntry.Shape.Square, C(90, 153, 255), "Mécha de votre équipe", null, "big");
					break;
				case "drapeau":
					A(LegendEntry.Shape.Square, C(77, 166, 248), "Drapeau et base : équipe bleue", null, "big");
					A(LegendEntry.Shape.Square, C(242, 99, 74), "Drapeau et base : équipe rouge", null, "big");
					A(LegendEntry.Shape.Disc, C(77, 166, 248), "Apparition (petits points)", C(242, 99, 74));
					A(LegendEntry.Shape.Area, C(211, 181, 123), "Escalier");
					A(LegendEntry.Shape.Area, C(76, 98, 103), "Galerie en hauteur");
					A(LegendEntry.Shape.Area, C(173, 164, 142), "Pont");
					A(LegendEntry.Shape.Area, C(53, 76, 83), "Canal");
					A(LegendEntry.Shape.Area, C(48, 55, 62), "Mur, abri");
					break;
				case "sabotage":
					A(LegendEntry.Shape.Frame, C(255, 214, 64), "Site de bombe (A, B)");
					A(LegendEntry.Shape.Disc, Blue, "Apparition : équipe bleue");
					A(LegendEntry.Shape.Disc, Red, "Apparition : équipe rouge");
					A(LegendEntry.Shape.Area, C(52, 58, 70), "Mur, bâtiment");
					A(LegendEntry.Shape.Area, C(150, 112, 74), "Caisse, abri bas");
					A(LegendEntry.Shape.Frame, C(235, 235, 240), "Toit, passerelle");
					break;
				case "duel":
					A(LegendEntry.Shape.Disc, Blue, "Apparition : bleu");
					A(LegendEntry.Shape.Disc, Red, "Apparition : rouge");
					A(LegendEntry.Shape.Line, C(235, 150, 60), "Ligne médiane");
					A(LegendEntry.Shape.Area, C(150, 112, 74), "Bloc central (abri)");
					break;
				case "arene":
					A(LegendEntry.Shape.Disc, Blue, "Apparition : équipe bleue");
					A(LegendEntry.Shape.Disc, Red, "Apparition : équipe rouge");
					A(LegendEntry.Shape.Area, C(52, 58, 70), "Mur");
					A(LegendEntry.Shape.Area, C(150, 112, 74), "Abri bas");
					break;
			}
			return l;
		}

		/// <summary>Les symboles dessinés par le jeu par-dessus la carte (communs à toutes).</summary>
		public static List<LegendEntry> Common(bool royale)
		{
			var l = new List<LegendEntry>
			{
				new(LegendEntry.Shape.Arrow, new Color(1f, 0.92f, 0.3f), I18n.T("Vous (et votre regard)")),
				new(LegendEntry.Shape.Disc, new Color(0.35f, 0.78f, 1f), I18n.T("Équipier")),
				new(LegendEntry.Shape.Diamond, new Color(1f, 0.85f, 0.2f), I18n.T("Ping (clic gauche : le retirer)")),
			};
			if (royale)
			{
				l.Add(new(LegendEntry.Shape.Dashed, new Color(1f, 0.9f, 0.3f), I18n.T("Trajet de l'avion")));
				l.Add(new(LegendEntry.Shape.Ring, new Color(0.25f, 0.6f, 1f), I18n.T("Zone sûre")));
				l.Add(new(LegendEntry.Shape.Ring, Colors.White, I18n.T("Prochaine zone")));
				l.Add(new(LegendEntry.Shape.Area, new Color(0.45f, 0.1f, 0.8f, 0.6f), I18n.T("Hors zone : dégâts")));
			}
			return l;
		}
	}
}
