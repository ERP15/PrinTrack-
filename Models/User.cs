namespace PrintTrack.Models
{
    public class User
    {
        public int Id { get; set; }
        public string user_email { get; set; } = null!;
        public string username { get; set; } = null!;
        public string password { get; set; } = null!;
        public string user_role { get; set; } = "user";
    }
}
