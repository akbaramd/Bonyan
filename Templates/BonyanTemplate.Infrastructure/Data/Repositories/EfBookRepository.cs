using Bonyan.EntityFrameworkCore.Repositories;
using Bonyan.Domain;
using BonyanTemplate.Domain.Books;

namespace BonyanTemplate.Infrastructure.Data.Repositories;

public class EfBookRepository : EfCoreBonRepository<Book,BookId,BonyanTemplateDbContext>, IBooksRepository
{
}
