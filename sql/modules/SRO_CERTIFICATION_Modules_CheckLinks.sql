USE SRO_CERTIFICATION

-- Module links
SELECT CONCAT(ServerCord.ID,'P') AS 'ID',
CONCAT('( ',sp.ID,' ) ',mp.Name) AS 'Parent',
CONCAT(smp.PublicIP,':',sp.BindPort) AS 'IP:Port',
CONCAT('( ',sc.ID,' ) ',mc.Name) AS 'Child',
CONCAT(smc.PublicIP,':',sc.BindPort) AS 'IP:Port'
FROM ServerCord
JOIN ServerBody AS sp ON sp.ID = ServerCord.ParentID
JOIN ServerBody AS sc ON sc.ID = ServerCord.ChildID
JOIN Module AS mp ON sp.ModuleID = mp.ID
JOIN Module AS mc ON sc.ModuleID = mc.ID
JOIN ServerMachine AS smp ON sp.MachineID = smp.ID
JOIN ServerMachine AS smc ON sc.MachineID = smc.ID

-- SR_GameServer x IP (MachineManager)
SELECT CONCAT('( ',s.ID,' ) ',m.Name) as 'Game Server',
CONCAT(sm.ID,':',sm.Name) as 'ID:Machine Name',
sm.PublicIP,sm.PrivateIP
FROM ServerBody AS s
JOIN Module as m ON s.ModuleID = m.ID
JOIN ServerMachine sm ON sm.ID = s.MachineID
WHERE m.Name = 'SR_GameServer'