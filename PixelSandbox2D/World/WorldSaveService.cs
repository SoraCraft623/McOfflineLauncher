using System;
using System.IO;
using System.Text;
#if NETFRAMEWORK
using System.Runtime.Serialization.Json;
using System.Xml;
#else
using System.Text.Json;
#endif

namespace PixelSandbox2D.World
{
    /// <summary>
    /// 轻量级 JSON 存档读写服务（无第三方依赖、无网络依赖、兼容 PublishSingleFile 单文件打包）。
    /// </summary>
    internal static class WorldSaveService
    {
        public const int CurrentFormatVersion = 3;
        public const string DefaultSaveFileName = "sandbox_egg.json";

#if !NETFRAMEWORK
        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };
#endif

        /// <summary>
        /// 单文件安全默认存档路径：位于程序基目录（AppContext.BaseDirectory）下的 sandbox_egg.json。
        /// </summary>
        public static string GetDefaultSaveFilePath()
        {
            return Path.Combine(AppContext.BaseDirectory, DefaultSaveFileName);
        }

        public static string Serialize(WorldSaveData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException("data");
            }

#if NETFRAMEWORK
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(WorldSaveData));
            using (MemoryStream ms = new MemoryStream())
            {
                using (XmlDictionaryWriter writer = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, true, true, "  "))
                {
                    serializer.WriteObject(writer, data);
                    writer.Flush();
                }

                return Encoding.UTF8.GetString(ms.ToArray());
            }
#else
            return JsonSerializer.Serialize(data, SerializerOptions);
#endif
        }

        public static WorldSaveData Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new FormatException("存档文件内容为空。");
            }

            WorldSaveData data;
#if NETFRAMEWORK
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(WorldSaveData));
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            using (MemoryStream ms = new MemoryStream(bytes))
            {
                data = serializer.ReadObject(ms) as WorldSaveData;
            }
#else
            data = JsonSerializer.Deserialize<WorldSaveData>(json, SerializerOptions);
#endif

            if (data == null)
            {
                throw new FormatException("无法解析 JSON 存档。");
            }

            Validate(data);
            return data;
        }

        public static void SaveToFile(string filePath, WorldSaveData data)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("存档路径不能为空。", "filePath");
            }

            string directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = Serialize(data);
            File.WriteAllText(filePath, json, Encoding.UTF8);
        }

        public static WorldSaveData LoadFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                throw new FileNotFoundException("找不到指定的存档文件。", filePath);
            }

            string json = File.ReadAllText(filePath, Encoding.UTF8);
            return Deserialize(json);
        }

        private static void Validate(WorldSaveData data)
        {
            if (data.Version <= 0 || data.Version > CurrentFormatVersion)
            {
                throw new FormatException("不支持的存档版本: " + data.Version);
            }

            if (data.Width < 32 || data.Height < 24)
            {
                throw new FormatException("存档地图尺寸无效。");
            }

            if (string.IsNullOrWhiteSpace(data.BlocksRle))
            {
                throw new FormatException("存档缺少方块数据。");
            }
        }
    }
}
