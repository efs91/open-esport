using System.Collections.Generic;
using Godot;
using OpenEsport.Core;
using Openesport.Online;

/// <summary>
/// Capture de la présentation avant le départ avec une équipe fictive (cartes de base : pas de compte) :
/// Godot --path . --script res://tools/legends/presentation_preview.gd -- --out=C:/x.png [--champion]
/// </summary>
public partial class PresentationPreview : Node
{
	public string Out = "user://presentation.png";
	public int Frames = 90;
	public bool Champion;
	private PresentationOverlay _overlay;
	private int _frames;

	public override void _Ready()
	{
		_overlay = new PresentationOverlay();
		AddChild(_overlay);
	}

	public override void _Process(double delta)
	{
		var roster = new List<RosterEntry>
		{
			new RosterEntry { Id = 1, Team = 0, Name = "Moi", Legend = (byte)LegendId.Halden },
			new RosterEntry { Id = 2, Team = 0, Name = "Coéquipier", Legend = (byte)LegendId.Vesper },
			new RosterEntry { Id = 3, Team = 0, Name = "BOT Rook", IsBot = true, Legend = (byte)LegendId.Tether },
			new RosterEntry { Id = 4, Team = 1, Name = "Adversaire", Legend = (byte)LegendId.Solace },
			new RosterEntry { Id = 5, Team = 1, Name = "Son coéquipier", Legend = (byte)LegendId.Kestrel },
		};
		var m = new MatchStatus { Phase = MatchPhase.Presenting, Countdown = (byte)(Champion ? 4 : 13), ChampionTeam = 1, ChampionPlayer = 4, ChampionStage = Champion };
		_overlay.Refresh(roster, 1, 0, m, GameMode.BattleRoyale);
		if (++_frames == Frames) { GetViewport().GetTexture().GetImage().SavePng(Out); GetTree().Quit(); }
	}
}
