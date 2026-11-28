using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace DirectCoop
{
    internal sealed class DirectEndpoint
    {
        public const string ProtocolFamily = "sod-direct-";
        public const string Prefix = ProtocolFamily + "v2|";
        public const ushort Port = 47770;
        public const int MaxTicketBytes = 2048;
        private const int KeyLength = 32;

        public string Address { get; }
        private string Key { get; }

        private DirectEndpoint(string address, string key)
        {
            Address = address;
            Key = key;
        }

        public static DirectEndpoint Create(string configuredAddress)
        {
            var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up);
            string address = string.IsNullOrWhiteSpace(configuredAddress)
                ? interfaces.Where(adapter => IsTailscale(adapter.Name) || IsTailscale(adapter.Description))
                    .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                    .Select(entry => entry.Address.ToString())
                    .FirstOrDefault(IsPrivateAddress)
                : configuredAddress.Trim();

            if (!IsPrivateAddress(address) || !interfaces
                    .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                    .Any(entry => entry.Address.ToString() == address))
                return null;

            var key = new byte[KeyLength];
            using (var random = RandomNumberGenerator.Create())
                random.GetBytes(key);
            return new DirectEndpoint(address, Convert.ToBase64String(key));
        }

        public static DirectEndpoint Parse(string payload)
        {
            if (payload == null || !payload.StartsWith(Prefix, StringComparison.Ordinal))
                return null;

            string[] fields = payload.Split('|');
            if (fields.Length != 3 || !IsPrivateAddress(fields[1]) || fields[2].Length != 44)
                return null;

            Span<byte> key = stackalloc byte[KeyLength];
            return Convert.TryFromBase64String(fields[2], key, out int length) && length == KeyLength
                ? new DirectEndpoint(fields[1], fields[2])
                : null;
        }

        public string ForLobby() => Prefix + Address + "|" + Key;

        public string ProtectProfile(string profile, byte[] ticket, int ticketLength) =>
            Key + "|" + profile + "|" + Convert.ToBase64String(ticket, 0, ticketLength);

        public bool TryReadCredentials(string value, out string profile, out byte[] ticket)
        {
            profile = null;
            ticket = null;
            if (value == null || value.Length <= Key.Length + 1 || value[Key.Length] != '|')
                return false;

            int difference = 0;
            for (int i = 0; i < Key.Length; i++)
                difference |= value[i] ^ Key[i];
            if (difference != 0)
                return false;

            int separator = value.IndexOf('|', Key.Length + 1);
            int maxEncodedTicket = (MaxTicketBytes + 2) / 3 * 4;
            if (separator <= Key.Length + 1 || value.Length - separator - 1 > maxEncodedTicket)
                return false;

            Span<byte> buffer = stackalloc byte[MaxTicketBytes];
            if (!Convert.TryFromBase64Chars(value.AsSpan(separator + 1), buffer, out int length) || length == 0)
                return false;

            profile = value.Substring(Key.Length + 1, separator - Key.Length - 1);
            ticket = buffer.Slice(0, length).ToArray();
            return true;
        }

        private static bool IsTailscale(string name) =>
            name.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsPrivateAddress(string text)
        {
            if (!IPAddress.TryParse(text, out var address) || address.AddressFamily != AddressFamily.InterNetwork ||
                address.ToString() != text)
                return false;

            byte[] bytes = address.GetAddressBytes();
            return bytes[0] == 10 || bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31 ||
                bytes[0] == 192 && bytes[1] == 168 || bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127;
        }
    }
}
