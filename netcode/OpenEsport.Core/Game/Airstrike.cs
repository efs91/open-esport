namespace OpenEsport.Core
{
	/// <summary>
	/// Frappes aériennes (Halden : frappe d'obus ; Kestrel : feu roulant). Chaque obus est annoncé (événement Explosion, C = *Incoming)
	/// <see cref="FallSeconds"/> avant son impact : le client fait tomber un missile jusqu'au point, et l'impact (C = *Impact) arrive avec les dégâts.
	/// </summary>
	public static class Airstrike
	{
		public const byte HaldenImpact = 21, HaldenIncoming = 22, KestrelIncoming = 23, KestrelImpact = 24;
		/// <summary>Temps de chute d'un missile, de l'annonce à l'impact (s).</summary>
		public const float FallSeconds = 0.9f;

		public static bool IsIncoming(byte kind) => kind == HaldenIncoming || kind == KestrelIncoming;
		public static bool IsImpact(byte kind) => kind == HaldenImpact || kind == KestrelImpact;
	}
}
