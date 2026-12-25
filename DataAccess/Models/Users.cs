using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DataAccess.Models
{
    public class Users : IUsers, ILogin
    { 
        public string PhoneNo { get; set; } = string.Empty;
        public int IsActive { get; set; }
        public string Role { get; set; } = "Member";
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public int UID { get; set; }
        public string Name { get; set; } = string.Empty;
    }
    public interface IUsers
    {
        public int UID { get; set; }
        public string Name { get; set; }

    }
    public interface ILogin
    {
        public string Email { get; set; }
        public string Password { get; set; }
    }
    
}
