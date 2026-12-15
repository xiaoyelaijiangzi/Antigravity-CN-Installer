using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AntigravityCNInstaller
{
    public static class AsarReader
    {
        public static void AssertNotReparsePoint(string path, string label)
        {
            if (File.Exists(path))
            {
                FileAttributes attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidOperationException(
                        string.Format("安全门禁拦截：{0} ({1}) 是符号链接或联接点，已中止操作。", label, path));
                }
            }
        }

        public static string ComputeSha256(string filePath)
        {
            using (FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("X2"));
                }
                return sb.ToString();
            }
        }

        public static string ReadPackageVersion(string asarPath)
        {
            if (!File.Exists(asarPath))
            {
                throw new FileNotFoundException("找不到 app.asar 文件。", asarPath);
            }

            using (FileStream fs = new FileStream(asarPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (BinaryReader br = new BinaryReader(fs))
            {
                if (fs.Length < 16)
                {
                    throw new InvalidDataException("app.asar 文件过小，格式无效。");
                }

                uint hdrPickleLen = br.ReadUInt32();
                uint hdrLen = br.ReadUInt32();
                uint strPickleLen = br.ReadUInt32();
                uint strLen = br.ReadUInt32();

                if (hdrPickleLen != 4 || strLen == 0 || strLen > 32 * 1024 * 1024 || 16 + (long)strLen > fs.Length)
                {
                    throw new InvalidDataException("app.asar 头部长度异常，无法解析。");
                }

                byte[] hdrBytes = br.ReadBytes((int)strLen);
                string hdrJson = Encoding.UTF8.GetString(hdrBytes);

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 32 * 1024 * 1024;
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(hdrJson);
                if (root == null || !root.ContainsKey("files"))
                {
                    throw new InvalidDataException("app.asar 索引中缺少 files 字段。");
                }

                Dictionary<string, object> files = root["files"] as Dictionary<string, object>;
                if (files == null || !files.ContainsKey("package.json"))
                {
                    throw new InvalidDataException("app.asar 索引中缺少 package.json。");
                }

                Dictionary<string, object> pkgMeta = files["package.json"] as Dictionary<string, object>;
                if (pkgMeta == null || !pkgMeta.ContainsKey("offset") || !pkgMeta.ContainsKey("size"))
                {
                    throw new InvalidDataException("package.json 元数据缺少 offset 或 size。");
                }

                long offset = Convert.ToInt64(pkgMeta["offset"]);
                int size = Convert.ToInt32(pkgMeta["size"]);
                long dataStart = 8L + hdrLen;

                if (offset < 0 || size <= 0 || size > 1024 * 1024 || dataStart + offset + size > fs.Length)
                {
                    throw new InvalidDataException("package.json 数据偏移超出文件范围。");
                }

                fs.Seek(dataStart + offset, SeekOrigin.Begin);
                byte[] pkgBytes = br.ReadBytes(size);
                string pkgJson = Encoding.UTF8.GetString(pkgBytes);

                Dictionary<string, object> pkg = serializer.Deserialize<Dictionary<string, object>>(pkgJson);
                if (pkg == null || !pkg.ContainsKey("version") || pkg["version"] == null)
                {
                    throw new InvalidDataException("package.json 中未找到 version 字段。");
                }

                return pkg["version"].ToString().Trim();
            }
        }
    }
}
