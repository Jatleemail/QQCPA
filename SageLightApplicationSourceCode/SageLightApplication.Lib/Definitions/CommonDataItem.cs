using System;

namespace SageLightApplication.Lib.Definitions
{
    public class CommonDataItem : IEquatable<CommonDataItem>
    {
        public int ID { get; set; }
        public string Name { get; set; }

        public CommonDataItem()
        { }

        public CommonDataItem(int id, string name)
        {
            this.ID = id;
            this.Name = name;
        }

        public bool Equals(CommonDataItem other)
        {
            if (this.ID == other.ID)
                return true;
            else
                return false;
        }
    }    
}
