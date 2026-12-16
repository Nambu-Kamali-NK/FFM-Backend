namespace FFM.Workforce.Domain.Entities
{
    public class AccountStatusLookup
    {
        public int Id { get; private set; }
        public string Code { get; private set; } = string.Empty;
        public string Name { get; private set; } = string.Empty;

        private AccountStatusLookup() { }

        public AccountStatusLookup(int id, string code, string name)
        {
            Id = id;
            Code = code;
            Name = name;
        }
    }
}
