using System.Globalization;
using System.Text;
using CleverWeb.Data;
using CleverWeb.Features.Membro.ViewModels;
using CleverWeb.Infrastructure.Tenant;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace CleverWeb.Features.Membro.Services;

public sealed class ImportacaoMembrosService(CleverDbContext db, ITenantAccessor acesso, IValidator<MembroViewModel> validador)
{
    public const int LimiteArquivo = 1024 * 1024;
    public const int LimiteRegistros = 5000;
    private static readonly string[] FormatosData = ["d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd"];

    public async Task<PreviaImportacaoMembros> AnalisarAsync(int tenantId, Stream arquivo, CancellationToken cancellationToken)
    {
        VerificarAcesso();
        using var leitor = new StreamReader(arquivo, new UTF8Encoding(false, true));
        var conteudo = await leitor.ReadToEndAsync(cancellationToken);
        using var parser = new TextFieldParser(new StringReader(conteudo));
        parser.SetDelimiters(conteudo.Split('\n', 2)[0].Contains(';') ? ";" : ",");
        parser.HasFieldsEnclosedInQuotes = true;

        var colunas = (parser.ReadFields() ?? []).Select(NormalizarColuna).ToArray();
        var colunaNome = Array.FindIndex(colunas, coluna => coluna is "NOME" or "NOMECOMPLETO");
        var colunaNascimento = Array.FindIndex(colunas, coluna => coluna is "DATADENASCIMENTO" or "DATANASCIMENTO" or "NASCIMENTO");
        var colunaTelefone = Array.IndexOf(colunas, "TELEFONE");
        if (colunas.Length != 3 || colunaNome < 0 || colunaNascimento < 0 || colunaTelefone < 0)
            throw new InvalidDataException("Use as três colunas do modelo CSV: Nome, Data de nascimento e Telefone.");

        var candidatos = new List<MembroImportavel>();
        var pendencias = new List<PendenciaImportacaoMembro>();
        while (!parser.EndOfData)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (candidatos.Count + pendencias.Count >= LimiteRegistros)
                throw new InvalidDataException($"Divida o arquivo em lotes de até {LimiteRegistros} registros.");

            var linha = (int)parser.LineNumber;
            var campos = parser.ReadFields() ?? [];
            if (campos.Length != colunas.Length)
            {
                pendencias.Add(new(linha, "", "Quantidade incorreta de colunas."));
                continue;
            }

            var nome = campos[colunaNome].Trim();
            if (!DateTime.TryParseExact(campos[colunaNascimento].Trim(), FormatosData, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var data) || data == DateTime.MinValue)
            {
                pendencias.Add(new(linha, nome, "Data de nascimento ausente ou inválida."));
                continue;
            }

            var membro = new MembroViewModel { Nome = nome, DataNascimento = data, Telefone = campos[colunaTelefone].Trim() };
            var validacao = await validador.ValidateAsync(membro, cancellationToken);
            if (!validacao.IsValid)
                pendencias.Add(new(linha, nome, string.Join(" ", validacao.Errors.Select(erro => erro.ErrorMessage))));
            else
                candidatos.Add(new(linha, nome, data, membro.Telefone));
        }

        if (candidatos.Count + pendencias.Count == 0)
            throw new InvalidDataException("O CSV não contém membros.");

        var existentes = await ObterChavesAsync(tenantId, cancellationToken);
        var duplicados = candidatos.GroupBy(item => Chave(item.Nome, item.Nascimento))
            .Where(grupo => grupo.Count() > 1).Select(grupo => grupo.Key).ToHashSet();
        var novos = new List<MembroImportavel>();
        foreach (var item in candidatos)
        {
            var chave = Chave(item.Nome, item.Nascimento);
            if (existentes.Contains(chave))
                pendencias.Add(new(item.Linha, item.Nome, "Possível duplicidade com cadastro da congregação."));
            else if (duplicados.Contains(chave))
                pendencias.Add(new(item.Linha, item.Nome, "Nome e data de nascimento repetidos no arquivo."));
            else
                novos.Add(item);
        }

        return new(novos, pendencias.OrderBy(item => item.Linha).ToList());
    }

    public async Task<bool> ConfirmarAsync(int tenantId, IReadOnlyList<MembroImportavel> novos, CancellationToken cancellationToken)
    {
        VerificarAcesso();
        await using var transacao = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await db.Tenant.AnyAsync(tenant => tenant.Id == tenantId && tenant.Ativo, cancellationToken))
            return false;

        var existentes = await ObterChavesAsync(tenantId, cancellationToken);
        if (novos.Count == 0 || novos.Any(item => !existentes.Add(Chave(item.Nome, item.Nascimento))))
            return false;

        var agora = DateTime.UtcNow;
        db.Membro.AddRange(novos.Select(item => new Models.Membro
        {
            TenantId = tenantId,
            Nome = item.Nome,
            DataNascimento = item.Nascimento,
            Telefone = item.Telefone,
            DataCadastro = agora
        }));
        await db.SaveChangesAsync(cancellationToken);
        await transacao.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<HashSet<(string Nome, DateTime Data)>> ObterChavesAsync(int tenantId, CancellationToken cancellationToken)
    {
        var membros = await db.Membro.IgnoreQueryFilters().Where(membro => membro.TenantId == tenantId)
            .Select(membro => new { membro.Nome, membro.DataNascimento }).ToListAsync(cancellationToken);
        return membros.Select(membro => Chave(membro.Nome, membro.DataNascimento)).ToHashSet();
    }

    private void VerificarAcesso()
    {
        if (!acesso.IsGlobalAdmin)
            throw new UnauthorizedAccessException();
    }

    private static (string Nome, DateTime Data) Chave(string nome, DateTime nascimento)
    {
        var espacos = nome.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return (SemAcentos(string.Join(' ', espacos)), nascimento.Date);
    }

    private static string NormalizarColuna(string coluna) => new(SemAcentos(coluna).Where(char.IsLetterOrDigit).ToArray());

    private static string SemAcentos(string texto) => new string(texto.Normalize(NormalizationForm.FormD)
        .Where(letra => CharUnicodeInfo.GetUnicodeCategory(letra) != UnicodeCategory.NonSpacingMark).ToArray()).ToUpperInvariant();
}
