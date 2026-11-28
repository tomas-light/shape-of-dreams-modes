using System;
using DirectCoop;

const string Profile = "profile-id";
var keyBytes = new byte[32];
string key = Convert.ToBase64String(keyBytes);
keyBytes[0] = 1;
string otherKey = Convert.ToBase64String(keyBytes);

foreach (string address in new[] { "10.1.2.3", "172.16.0.1", "172.31.0.1", "192.168.1.2", "100.64.0.1", "100.127.0.1" })
    Require(DirectEndpoint.Parse(Payload(address, key))?.Address == address, $"Expected to accept {address}");

foreach (string address in new[] { "8.8.8.8", "172.15.0.1", "172.32.0.1", "100.63.0.1", "100.128.0.1",
    "127.0.0.1", "192.168.1", "::1", "host.local", "192.168.1.2:47770", "192.168.001.2" })
    Require(DirectEndpoint.Parse(Payload(address, key)) == null, $"Expected to reject {address}");

Require(DirectEndpoint.Parse("76561198000000000") == null, "Preserve regular Steam server addresses");
Require(DirectEndpoint.Parse(Payload("100.64.0.1", "short")) == null, "Reject a short key");
Require(DirectEndpoint.Parse(Payload("100.64.0.1", new string('-', 44))) == null, "Reject a malformed key");

var endpoint = DirectEndpoint.Parse(Payload("100.64.0.1", key));
var other = DirectEndpoint.Parse(Payload("100.64.0.1", otherKey));
byte[] ticket = { 12, 34, 56, 78 };
Require(endpoint.ForLobby() == Payload("100.64.0.1", key), "Round-trip the endpoint");
Require(endpoint.TryReadCredentials(endpoint.ProtectProfile(Profile, ticket, 3), out string profile, out byte[] decoded) &&
    profile == Profile && decoded.AsSpan().SequenceEqual(ticket.AsSpan(0, 3)),
    "Recover the game profile ID and exact Steam ticket");
Require(!endpoint.TryReadCredentials(Profile, out _, out _), "Reject a stock authentication message");
Require(!endpoint.TryReadCredentials(other.ProtectProfile(Profile, ticket, ticket.Length), out _, out _),
    "Reject another lobby’s key");
Require(!endpoint.TryReadCredentials(endpoint.ProtectProfile("", ticket, ticket.Length), out _, out _), "Reject an empty profile");
Require(!endpoint.TryReadCredentials(endpoint.ProtectProfile(Profile, ticket, 0), out _, out _), "Reject an empty ticket");
Require(!endpoint.TryReadCredentials(key + "|" + Profile + "|invalid-base64", out _, out _), "Reject a malformed ticket");
byte[] oversized = new byte[DirectEndpoint.MaxTicketBytes + 1];
Require(!endpoint.TryReadCredentials(endpoint.ProtectProfile(Profile, oversized, oversized.Length), out _, out _),
    "Reject an oversized ticket");
Require(DirectEndpoint.Parse("sod-direct-v1|100.64.0.1|" + key) == null, "Reject the previous protocol version");
Console.WriteLine("Direct lobby endpoint and credentials passed.");

static string Payload(string address, string key) => DirectEndpoint.Prefix + address + "|" + key;

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
