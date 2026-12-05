using System.Net;

namespace TqkLibrary.Proxy.Authentications
{
    public class ProxyCredential : BaseProxyAuthentication
    {
        public ProxyCredential(string userName, string password)
        {
            if (string.IsNullOrWhiteSpace(userName)) throw new ArgumentNullException(nameof(userName));
            // An empty password is a credential like any other (RFC 1929 and RFC 7617 allow it);
            // whether to accept it is the handler's decision.
            if (password is null) throw new ArgumentNullException(nameof(password));
            UserName = userName;
            Password = password;
        }

        public string UserName { get; }
        public string Password { get; set; }

        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj))
                return true;

            if (obj is ProxyCredential proxyCredential)
            {
                // Field by field: comparing hash codes of "{UserName}|{Password}" made "a" + "b|c"
                // equal to "a|b" + "c", and any two credentials whose hashes collide equal too.
                return string.Equals(UserName, proxyCredential.UserName, StringComparison.Ordinal)
                    && _FixedTimeEquals(Password, proxyCredential.Password);
            }

            return false;
        }

        public static explicit operator NetworkCredential(ProxyCredential proxyCredential)
            => new NetworkCredential(proxyCredential.UserName, proxyCredential.Password);

        public static implicit operator ProxyCredential(NetworkCredential networkCredential)
            => new ProxyCredential(networkCredential.UserName, networkCredential.Password);

        public override int GetHashCode()
        {
            unchecked
            {
                return (StringComparer.Ordinal.GetHashCode(UserName) * 397) ^ StringComparer.Ordinal.GetHashCode(Password ?? string.Empty);
            }
        }

        // Does not stop at the first differing character, so the time taken does not tell how
        // much of a guessed password was right.
        static bool _FixedTimeEquals(string? a, string? b)
        {
            if (a is null || b is null) return a is null && b is null;
            int diff = a.Length ^ b.Length;
            int length = Math.Min(a.Length, b.Length);
            for (int i = 0; i < length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
