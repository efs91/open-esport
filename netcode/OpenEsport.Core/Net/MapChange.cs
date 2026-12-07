namespace OpenEsport.Core
{
	/// <summary>
	/// Le serveur passe sur une autre carte sans couper la connexion (le lobby d'attente, puis la carte de la partie) :
	/// le jeu charge la carte <see cref="Key"/> (voir <see cref="Maps"/>), vérifie son empreinte, et reprend avec la nouvelle origine des positions.
	/// </summary>
	public sealed class MapChange
	{
		public string Key = "";
		public uint WorldChecksum;
		public float MinX, MinY, MinZ;
		public Vec3 Spawn;
		/// <summary>Tick du serveur au changement : les instantanés plus anciens (encore sur l'ancienne carte) sont ignorés.</summary>
		public uint Tick;

		public void Write(BitWriter w)
		{
			w.WriteByte((byte)MsgType.MapChange);
			w.WriteString(Key, 32);
			w.WriteUInt32(WorldChecksum);
			w.WriteFloat(MinX); w.WriteFloat(MinY); w.WriteFloat(MinZ);
			w.WriteVec3(Spawn);
			w.WriteUInt32(Tick);
		}

		public static MapChange Read(BitReader r) => new MapChange
		{
			Key = r.ReadString(), WorldChecksum = r.ReadUInt32(), MinX = r.ReadFloat(), MinY = r.ReadFloat(), MinZ = r.ReadFloat(), Spawn = r.ReadVec3(), Tick = r.ReadUInt32(),
		};
	}
}
