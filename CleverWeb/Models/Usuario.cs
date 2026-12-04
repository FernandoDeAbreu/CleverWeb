namespace CleverWeb.Models
{
    public class Usuario
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public Tenant Tenant { get; set; } = null!;
        public int MembroId { get; set; }
        public Membro? Membro { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public bool Ativo { get; set; } = true;
        public bool IsGlobalAdmin { get; set; } = false;
    }
}
