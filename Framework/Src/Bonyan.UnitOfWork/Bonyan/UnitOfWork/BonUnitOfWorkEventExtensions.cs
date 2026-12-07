namespace Bonyan.UnitOfWork;

public static class BonUnitOfWorkEventExtensions
{
    public static UnitOfWorkEventRecord EnqueueLocalEvent(
        this IBonUnitOfWork unitOfWork,
        object eventData,
        bool useOutbox = false)
    {
        return Enqueue(unitOfWork, eventData, BonUnitOfWorkEventChannel.Local, useOutbox);
    }

    public static UnitOfWorkEventRecord EnqueueDistributedEvent(
        this IBonUnitOfWork unitOfWork,
        object eventData,
        bool useOutbox = true)
    {
        return Enqueue(unitOfWork, eventData, BonUnitOfWorkEventChannel.Distributed, useOutbox);
    }

    private static UnitOfWorkEventRecord Enqueue(
        IBonUnitOfWork unitOfWork,
        object eventData,
        BonUnitOfWorkEventChannel channel,
        bool useOutbox)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(eventData);

        var eventRecord = new UnitOfWorkEventRecord(
            eventData.GetType(),
            eventData,
            BonEventOrderGenerator.GetNext(),
            useOutbox);

        if (channel == BonUnitOfWorkEventChannel.Local)
        {
            unitOfWork.AddOrReplaceLocalEvent(eventRecord);
        }
        else
        {
            unitOfWork.AddOrReplaceDistributedEvent(eventRecord);
        }

        return eventRecord;
    }
}
