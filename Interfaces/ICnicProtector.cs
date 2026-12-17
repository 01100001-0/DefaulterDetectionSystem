namespace DefaulterDetectionSystem.Interfaces;

public interface ICnicProtector
{
    string Encrypt(string normalizedCnic);
    string Decrypt(string encryptedCnic);
}
