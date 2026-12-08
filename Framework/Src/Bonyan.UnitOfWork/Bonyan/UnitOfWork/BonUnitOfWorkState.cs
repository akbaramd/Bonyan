namespace Bonyan.UnitOfWork;

/// <summary>The lifecycle of an owning unit of work. Terminal outcomes never permit further writes.</summary>
public enum BonUnitOfWorkState
{
    Created,
    Reserved,
    Active,
    Completing,
    Committed,
    RollingBack,
    RolledBack,
    Faulted,
    Committing
}
