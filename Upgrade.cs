using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Collections.Generic;

namespace Negar
{
    // Discover earlier installations by data format, never by executable name.
    internal static class Upgrade
    {
        static bool Plain(string path)
        {
            return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
        }

        static bool Recognized(string path)
        {
            if(!File.Exists(path) || !Plain(path)) return false;
            using(var reader=XmlReader.Create(path,new XmlReaderSettings{
                DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16000000}))
            {
                if(reader.MoveToContent()!=XmlNodeType.Element || reader.Name!="Library") return false;
                var fields=new HashSet<string>();
                while(reader.Read())
                    if(reader.NodeType==XmlNodeType.Element && reader.Depth==1) fields.Add(reader.Name);
                return new[]{"Photos","History","Albums","Favorites","Minutes","Selection","DeadlineUtc"}.All(fields.Contains);
            }
        }

        public static Library Open(string parent)
        {
            string root=Path.Combine(parent,"Negar");
            if(File.Exists(Path.Combine(root,"Library.xml")) || File.Exists(Path.Combine(root,"Previous.xml")))
                return Library.Open(root);

            var candidates=new List<FileInfo>();
            foreach(string folder in Directory.EnumerateDirectories(parent))
            {
                if(string.Equals(root,folder,StringComparison.OrdinalIgnoreCase)) continue;
                // Design trials use throwaway libraries with the same XML schema.
                string name=Path.GetFileName(folder);
                if(name.StartsWith("Negar-Logo",StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith("-Preview",StringComparison.OrdinalIgnoreCase))continue;
                string photos=Path.Combine(folder,"Photos");
                if(!Directory.Exists(photos)) continue;
                try
                {
                    if(!Plain(folder) || !Plain(photos)) continue;
                    foreach(string filename in new[]{"Library.xml","Previous.xml"})
                    {
                        string path=Path.Combine(folder,filename);
                        try { if(Recognized(path)) {candidates.Add(new FileInfo(path));break;} }
                        catch(XmlException) {continue;}
                    }
                }
                catch(UnauthorizedAccessException) {continue;}
                catch(IOException) {continue;}
            }
            if(candidates.Count==0) return Library.Open(root);
            var prior=candidates.OrderByDescending(c=>c.LastWriteTimeUtc).First();
            var source=Library.Open(prior.DirectoryName);
            if(source.Recovered && source.Photos.Count==0 && source.Albums.Count==0)
                throw new InvalidDataException("Older library could not be read.");
            // Publish the index last. A failed copy can be retried on the next launch.
            Directory.CreateDirectory(root);
            var destination=Path.Combine(root,"Photos");
            Directory.CreateDirectory(destination);
            if(!Plain(root) || !Plain(destination)) throw new IOException("Unexpected linked data folder.");
            foreach(var photo in source.Photos)
            {
                if(!Plain(photo.File)) throw new IOException("Unexpected linked photo.");
                var file=Path.Combine(destination,photo.Key+".photo");
                if(File.Exists(file))
                {
                    if(!Plain(file) || new FileInfo(file).Length!=new FileInfo(photo.File).Length)
                        throw new IOException("Conflicting local photo.");
                    continue;
                }
                string temporary=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                try { File.Copy(photo.File,temporary); File.Move(temporary,file); }
                finally {if(File.Exists(temporary)) File.Delete(temporary);}
            }
            source.Root=root;
            source.Save();
            return Library.Open(root);
        }
    }
}
