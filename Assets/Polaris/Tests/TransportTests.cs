using System.Collections;
using NUnit.Framework;
using Unity.Networking.Transport;
using UnityEngine;
using UnityEngine.TestTools;

namespace Polaris.Tests
{
    public class TransportTests
    {
        [UnityTest]
        public IEnumerator LocalClientExchangesPacketWithHost()
        {
            using var host = NetworkDriver.Create();
            using var client = NetworkDriver.Create();
            Assert.AreEqual(0, host.Bind(NetworkEndpoint.LoopbackIpv4.WithPort(0)));
            Assert.AreEqual(0, host.Listen());
            var clientConnection = client.Connect(host.GetLocalEndpoint());
            NetworkConnection peer = default;
            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline)
            {
                host.ScheduleUpdate().Complete();
                client.ScheduleUpdate().Complete();
                if (!peer.IsCreated) peer = host.Accept();
                NetworkEvent.Type clientEvent;
                while ((clientEvent = clientConnection.PopEvent(client, out var received)) != NetworkEvent.Type.Empty)
                {
                    if (clientEvent == NetworkEvent.Type.Connect)
                    {
                        Assert.AreEqual(0, client.BeginSend(clientConnection, out var writer));
                        writer.WriteInt(31);
                        Assert.Greater(client.EndSend(writer), 0);
                    }
                    if (clientEvent == NetworkEvent.Type.Data)
                    {
                        Assert.AreEqual(32, received.ReadInt());
                        yield break;
                    }
                }
                if (peer.IsCreated && peer.PopEvent(host, out var packet) == NetworkEvent.Type.Data)
                {
                    Assert.AreEqual(31, packet.ReadInt());
                    Assert.AreEqual(0, host.BeginSend(peer, out var reply));
                    reply.WriteInt(32);
                    Assert.Greater(host.EndSend(reply), 0);
                }
                yield return null;
            }
            Assert.Fail("Timed out waiting for a loopback response from the host.");
        }
    }
}
