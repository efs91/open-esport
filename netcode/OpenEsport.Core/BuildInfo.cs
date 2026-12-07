namespace OpenEsport.Core
{
	/// <summary>Version du jeu, partagée par le client, le serveur de partie et le matchmaking. À changer à chaque release.</summary>
	public static class BuildInfo
	{
		public const string Version = "0.27";
		/// <summary>« 0.20 (protocole 41) ».</summary>
		public static string Describe => $"{Version} (protocole {Protocol.Version})";
	}
}
