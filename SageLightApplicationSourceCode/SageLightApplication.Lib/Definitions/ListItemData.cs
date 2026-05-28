using System;

namespace SageLightApplication.Lib.Definitions
{
    public class ListItemData : IEquatable<ListItemData>
    {
        public int ID { get; set; }
        public string Name { get; set; }

        public ListItemData()
        { }

        public ListItemData(int id, string name)
        {
            this.ID = id;
            this.Name = name;
        }

        public bool Equals(ListItemData other)
        {
            if (this.ID == other.ID)
                return true;
            else
                return false;
        }
    }    
}
