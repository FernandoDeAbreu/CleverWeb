namespace CleverWeb.Data.Reports;

internal static class LogosInstitucionais
{
    private static readonly Lazy<byte[]> LogoComadesma = new(() => Carregar("Relatorios.logo-comadesma.png"));
    private static readonly Lazy<byte[]> LogoCgadb = new(() => Carregar("Relatorios.logo-cgadb.png"));

    public static byte[] Comadesma => LogoComadesma.Value;
    public static byte[] Cgadb => LogoCgadb.Value;

    private static byte[] Carregar(string recurso)
    {
        using var imagem = typeof(LogosInstitucionais).Assembly.GetManifestResourceStream(recurso)
            ?? throw new InvalidOperationException($"Logo institucional indisponível: {recurso}");
        using var dados = new MemoryStream();
        imagem.CopyTo(dados);
        return dados.ToArray();
    }
}
