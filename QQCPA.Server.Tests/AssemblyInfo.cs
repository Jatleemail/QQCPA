using Xunit;

// 集成测试共享同一个 sagelightdb 并各自开启事务；并行会互相死锁。
[assembly: CollectionBehavior(DisableTestParallelization = true)]
