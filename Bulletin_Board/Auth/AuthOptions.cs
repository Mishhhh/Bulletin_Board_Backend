namespace Bulletin_Board.Auth
{
    public sealed class AuthOptions
    {
        public const string SectionName = "Auth";

        public string Issuer { get; set; } = "BulletinBoard";
        public string Audience { get; set; } = "BulletinBoardClient";
        public string SigningKey { get; set; } = string.Empty;
        public int TokenLifetimeMinutes { get; set; } = 60;
    }
}
