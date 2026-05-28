using System.Runtime.Serialization.Json;
using System.IO;

namespace SageLightApplication.Lib.Helper
{
    public class DataDeserializer
    {
        // 将Json字符流反序列化为对象 
        public static T Deserialize<T>(Stream stream)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            return (T)serializer.ReadObject(stream);
        }
    }
}
