namespace LibreKO.Network;

public sealed class LoginConn : FramedConn
{
    public bool CryptoReady => CurrentProtocol is SeedProtocol { Ready: true };

    protected override WireProtocol NewProtocol() => new SeedProtocol();

    private sealed class SeedProtocol : WireProtocol
    {
        private volatile byte[]? _seed;

        public bool Ready => _seed != null;

        public override bool TransformsOutgoing => true;

        public override byte[] TransformOutgoing(byte[] body)
        {
            var seed = _seed;
            if (seed != null && body.Length > 0 && body[0] != (byte)LoginOpcodes.LS_CRYPTION)
                return LoginSeedCipher.Protect(body, seed);
            return body;
        }

        public override Packet? BuildIncoming(Packet raw)
        {
            var seed = _seed;
            var body = raw.GetBytes();
            if (seed != null && LoginSeedCipher.LooksLikeProtectedPacket(body))
                body = LoginSeedCipher.Unprotect(body, seed);

            if (seed == null && body.Length >= 2 && body[0] == (byte)LoginOpcodes.LS_CRYPTION)
            {
                int keyLen = body[1];
                if (keyLen > 0 && body.Length >= 2 + keyLen)
                    _seed = body[2..(2 + keyLen)];
            }

            return Packet.Wrap(body, body.Length);
        }
    }
}
