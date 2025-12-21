using Unity.Netcode.Components;

namespace CozyMenu
{
	// Owner-authoritative transform replication (replacement for ClientNetworkTransform).
	public sealed class CozyOwnerNetworkTransform : NetworkTransform
	{
		protected override bool OnIsServerAuthoritative() => false;
	}
}
