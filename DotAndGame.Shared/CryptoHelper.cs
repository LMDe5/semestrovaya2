using System.Security.Cryptography;

namespace DotAndGame.Shared
{
    public static class CryptoHelper
    {
        private const int SaltSize = 32;
        private const int IvSize = 16;
        private const int KeySize = 256;
        private const int Iterations = 10000;

        public static byte[] Encrypt(byte[] data, string password)
        {
            //генерируем случайную солт, IV
            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            var iv = RandomNumberGenerator.GetBytes(IvSize);
            var key = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256)
                .GetBytes(KeySize / 8); //получаем ключ для алгоритма aes

            using var aes = Aes.Create();
            aes.Key = key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7; //добавляем недостоющий байты, чтобы сумарный вес был четен 16 байт

            using var ms = new MemoryStream();
            using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
                cs.Write(data, 0, data.Length); //шифруем нашу информацию

            return salt.Concat(iv).Concat(ms.ToArray()).ToArray(); //возвращаем соль,IV,нашу зашифрованную информацию одной строкой
        }

        public static byte[] Decrypt(byte[] data, string password)
        {
            if (data.Length < SaltSize + IvSize) //если короче соли, IV, то не наш блок
                throw new InvalidDataException("Слишком короткий зашифрованный блок.");

            //извлекаем соль, IV, чтобы расшифровать
            var salt = data.Take(SaltSize).ToArray();
            var iv = data.Skip(SaltSize).Take(IvSize).ToArray();
            var other = data.Skip(SaltSize + IvSize).ToArray();//информация, которую надо расшифровать

            var key = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256)
                .GetBytes(KeySize / 8);

            using var aes = Aes.Create();
            aes.Key = key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var ms = new MemoryStream(other);
            using var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read);//обратный механизм шифрования aes
            using var result = new MemoryStream();
            cs.CopyTo(result);
            return result.ToArray();//возвращаем результат
        }
    }
}
