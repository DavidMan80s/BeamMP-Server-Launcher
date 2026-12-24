using System.Security.Cryptography;
using System.Text;

namespace BeamMPServerLauncher.Remote;

/// <summary>A paired phone as stored in settings.json. Only a hash of its token is kept.</summary>
public sealed record RemoteDevice
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string TokenHash { get; init; } = "";
    public DateTime PairedAt { get; init; }
}

public enum PairingStatus { None, Waiting, Paired, Expired, TooManyAttempts }

/// <summary>
/// Pairing codes and paired devices. A code is shown on the PC, works once, lasts five minutes and is cancelled
/// after five wrong guesses. A paired phone then holds a random 256-bit token in a cookie. Thread-safe.
/// </summary>
public sealed class RemotePairing(IEnumerable<RemoteDevice> devices, Action<IReadOnlyList<RemoteDevice>> save, TimeProvider? clock = null)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);
    private const int MaxFailures = 5;

    private readonly Lock _gate = new();
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private RemoteDevice[] _devices = devices.ToArray();
    private string? _code;
    private DateTimeOffset _expires;
    private int _failures;
    private PairingStatus _status = PairingStatus.None;

    public IReadOnlyList<RemoteDevice> Devices { get { lock (_gate) return _devices; } }

    public PairingStatus Status
    {
        get
        {
            lock (_gate)
            {
                ExpireIfOld();
                return _status;
            }
        }
    }

    public string NewCode()
    {
        lock (_gate)
        {
            _code = RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");
            _expires = _clock.GetUtcNow() + CodeLifetime;
            _failures = 0;
            _status = PairingStatus.Waiting;
            return _code;
        }
    }

    public void CancelCode()
    {
        lock (_gate)
        {
            _code = null;
            if (_status == PairingStatus.Waiting) _status = PairingStatus.None;
        }
    }

    /// <summary>Returns the new device's token, or null if the code is wrong or no longer valid.</summary>
    public string? Pair(string? code, string deviceName)
    {
        lock (_gate)
        {
            ExpireIfOld();
            if (_code is null) return null;
            string typed = new((code ?? "").Where(char.IsAsciiDigit).Take(16).ToArray());
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(typed), Encoding.ASCII.GetBytes(_code)))
            {
                if (++_failures >= MaxFailures)
                {
                    _code = null;
                    _status = PairingStatus.TooManyAttempts;
                }
                return null;
            }

            _code = null;
            _status = PairingStatus.Paired;
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var device = new RemoteDevice
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = deviceName,
                TokenHash = Hash(token),
                PairedAt = _clock.GetUtcNow().UtcDateTime,
            };
            _devices = [.. _devices, device];
            save(_devices);
            return token;
        }
    }

    public RemoteDevice? Find(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 128) return null;
        byte[] hash = Encoding.ASCII.GetBytes(Hash(token));
        lock (_gate)
            return _devices.FirstOrDefault(d => CryptographicOperations.FixedTimeEquals(hash, Encoding.ASCII.GetBytes(d.TokenHash)));
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            _devices = _devices.Where(d => d.Id != id).ToArray();
            save(_devices);
        }
    }

    private void ExpireIfOld()
    {
        if (_code is null || _clock.GetUtcNow() < _expires) return;
        _code = null;
        _status = PairingStatus.Expired;
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
