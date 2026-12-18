# 基于混合 ECS、自定义空间网格与无刚体物理的三维高度仿真架构

为支撑 4v4 乃至 5v5 规模的宏观会战（同屏 3,000～6,000+ 活跃单位以及数万枚跨陆地、海面、水下、空中四层作战域飞行的真实弹道弹体），同时保持玩法迭代效率，高频战斗模拟在 Unity ECS（`com.unity.entities` + Burst）中围绕 `(x, z, elevation)` 坐标运行，采用自定义空间哈希网格、多作战域流场寻路与解析式弹道碰撞，刻意排除 `com.unity.physics` 与 `NavMesh` 依赖。早期近景渲染通过 `com.unity.entities.graphics` 批量绘制 2.5D 分层图元（底盘、360° 独立旋转炮塔与高度偏移阴影），而战略 AI、观战界面与模块化兵种/阵营数据配置保留在托管 C# 层，由 `ScriptableObject` 烘焙驱动。

> **后续演进说明**：[ADR-0008](0008-stylized-3d-battlefield-and-strategic-zoom.md) 已用风格化三维模型取代近景 2.5D 分层图元方案；本记录关于混合 ECS 仿真、无刚体物理碰撞及数据驱动烘焙的其余决策继续有效。

## 影响与约束

- 阵营专属机制与单位属性必须编写为可组合的数据定义（由 `ScriptableObject` 资产烘焙为非托管 ECS 组件或 Blob 数据），禁止按具体兵种硬编码独立的 `MonoBehaviour` 脚本。
- 所有单位避让分离、悬崖与水面的弹道遮挡以及范围查询，均通过确定性空间网格与高度图统一结算，严禁依赖 Unity `Collider` 或 `Rigidbody` 组件。
