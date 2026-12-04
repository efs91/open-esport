using System.Collections.Generic;
using Godot;
using OpenEsport.Core;
using Openesport.Online;

/// <summary>
/// Capture de l'écran de choix des légendes avec une équipe fictive (Halden choisi, Vesper prise par un coéquipier) :
/// Godot --path . --script res://tools/legends/pick_preview.gd -- --out=C:/x.png
/// </summary>
public partial class LegendPickPreview : Node
{
	public string Out = "user://legend_pick.png";
	public int Frames = 90;
	private LegendPickOverlay _overlay;
	private int _frames;

	public override void _Ready()
	{
		_overlay = new LegendPickOverlay();
		AddChild(_overlay);
	}

	public override void _Process(double delta)
	{
		var roster = new List<RosterEntry>
		{
			new RosterEntry { Id = 1, Team = 0, Name = "Moi", Legend = (byte)LegendId.Halden },
			new RosterEntry { Id = 2, Team = 0, Name = "Coéquipier", Legend = (byte)LegendId.Vesper },
			new RosterEntry { Id = 3, Team = 0, Name = "BOT Rook", IsBot = true },
			new RosterEntry { Id = 4, Team = 1, Name = "Adversaire", Legend = (byte)LegendId.Solace },
		};
		_overlay.Refresh(roster, 1, 0, 23);
		if (++_frames == Frames) { GetViewport().GetTexture().GetImage().SavePng(Out); GetTree().Quit(); }
	}
}
