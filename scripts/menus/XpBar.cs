using Godot;
using Openesport.Online;
using Openesport.Utils;

namespace Openesport.Menus
{
	/// <summary>
	/// Un niveau et sa barre d'XP : « Niveau 3 » (avec un titre au besoin), la barre de l'XP faite dans le niveau, puis « 1 250 / 4 298 XP · encore 3 048 XP ».
	/// </summary>
	public static class XpBar
	{
		public static readonly Color Fill = new Color("4cc9f0");

		/// <summary>Bloc complet : titre (facultatif) et niveau, barre, détail de l'XP.</summary>
		public static Control Build(string title, LevelStat level, int fontSize = 15)
		{
			level ??= new LevelStat();
			var box = new VBoxContainer();
			box.AddThemeConstantOverride("separation", 3);
			if (!string.IsNullOrEmpty(title))
			{
				var t = new Label { Text = title, AutowrapMode = TextServer.AutowrapMode.WordSmart };
				t.AddThemeFontSizeOverride("font_size", fontSize);
				box.AddChild(t);
			}
			var lv = new Label { Text = I18n.T("Niveau {0}", level.Level) };
			lv.AddThemeFontSizeOverride("font_size", fontSize + 2);
			lv.AddThemeColorOverride("font_color", Fill);
			box.AddChild(lv);
			box.AddChild(Bar(level));
			var detail = new Label { Text = Detail(level), AutowrapMode = TextServer.AutowrapMode.WordSmart };
			detail.AddThemeFontSizeOverride("font_size", fontSize - 2);
			detail.AddThemeColorOverride("font_color", MenuStyle.Muted);
			box.AddChild(detail);
			return box;
		}

		/// <summary>La barre seule (XP faite dans le niveau sur l'XP du niveau).</summary>
		public static ProgressBar Bar(LevelStat level)
		{
			var bar = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10) };
			bar.Value = level.Next > 0 ? (double)level.Into / level.Next : 1;
			bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.08f), CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 });
			bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Fill, CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 });
			return bar;
		}

		/// <summary>« 1 250 / 4 298 XP · encore 3 048 XP » (niveau maximum : l'XP totale).</summary>
		public static string Detail(LevelStat level) => level.Next > 0
			? I18n.T("{0} / {1} XP  ·  encore {2} XP", level.Into.ToString("N0"), level.Next.ToString("N0"), (level.Next - level.Into).ToString("N0"))
			: I18n.T("{0} XP", level.Xp.ToString("N0"));
	}
}
