-- Your AgentServer settings
DECLARE @IP VARCHAR(16) = '192.168.1.121'



-- Some default variables to reduce complexity
USE SRO_CERTIFICATION
DECLARE @MachineName VARCHAR(32) = CONCAT('MachineManager','(',@IP,')')
DECLARE @DivisionId TINYINT = 22
DECLARE @FarmId TINYINT = 20
DECLARE @ShardId TINYINT = 3
-- Add/update Machine
DECLARE @MachineId INT = (SELECT TOP(1) ID FROM ServerMachine WHERE DivisionID = @DivisionId AND (PublicIP = @IP OR PrivateIP = @IP))
IF (@MachineId IS NULL)
	BEGIN
		INSERT INTO ServerMachine (DivisionID,Name,PublicIP,PrivateIP)
		VALUES (@DivisionId,@MachineName,@IP,@IP)
		SET @MachineId = (SELECT ID FROM ServerMachine WHERE DivisionID = @DivisionId AND (PublicIP = @IP OR PrivateIP = @IP))
	END
ELSE
	BEGIN
		UPDATE ServerMachine
		SET Name = @MachineName, PublicIP = @IP, PrivateIP = @IP
		FROM ServerMachine WHERE ID = @MachineId
	END
-- Check if some servers exists, otherwise create them
DECLARE @GlobalManagerId SMALLINT = (SELECT TOP(1) ServerBody.ID FROM ServerBody JOIN Module ON Module.ID = ModuleID WHERE Module.Name = 'GlobalManager')
DECLARE @FarmManagerId SMALLINT = (SELECT TOP(1) ServerBody.ID FROM ServerBody JOIN Module ON Module.ID = ModuleID WHERE Module.Name = 'FarmManager' AND FarmID = @FarmId)
DECLARE @ShardManagerId SMALLINT = (SELECT TOP(1) ServerBody.ID FROM ServerBody JOIN Module ON Module.ID = ModuleID WHERE Module.Name = 'SR_ShardManager' AND FarmID = @FarmId AND ShardID = @ShardId)
DECLARE @ModuleIdMachineManager TINYINT = (SELECT ID FROM Module WHERE Name = 'MachineManager')
DECLARE @MachineManagerId SMALLINT = (SELECT TOP(1) ID FROM ServerBody WHERE MachineID = @MachineId AND ModuleID = @ModuleIdMachineManager)
IF (@MachineManagerId IS NULL)
	BEGIN
		DECLARE @MachineManagerPort SMALLINT = (SELECT COALESCE(MAX(BindPort)+1000,25880) FROM ServerBody WHERE ModuleID = @ModuleIdMachineManager)
		INSERT INTO ServerBody (DivisionID,FarmID,ShardID,MachineID,ModuleID,ModuleType,CertifierID,BindPort)
		VALUES (@DivisionId,NULL,NULL,@MachineId,@ModuleIdMachineManager,0,@GlobalManagerId,@MachineManagerPort)
		SET @MachineManagerId = (SELECT TOP(1) ID FROM ServerBody WHERE MachineID = @MachineId AND ModuleID = @ModuleIdMachineManager)
		-- Link: GlobalManager -> MachineManager
		IF NOT EXISTS (SELECT 1 FROM ServerCord WHERE ParentID = @GlobalManagerId AND ChildID = @MachineManagerId)
			BEGIN
				INSERT INTO ServerCord (ParentID,ChildID,BindType)
				VALUES (@GlobalManagerId,@MachineManagerId,1)
			END
	END
DECLARE @ModuleIdGameServer TINYINT = (SELECT ID FROM Module WHERE Name = 'SR_GameServer')
DECLARE @ModuleIdAgentServer TINYINT = (SELECT ID FROM Module WHERE Name = 'AgentServer')
DECLARE @AgentServerId SMALLINT = (SELECT TOP(1) ID FROM ServerBody WHERE MachineID = @MachineId AND ModuleID = @ModuleIdAgentServer AND FarmID = @FarmId AND ShardID = @ShardId)
IF (@AgentServerId IS NULL)
	BEGIN
		DECLARE @AgentServerPort SMALLINT = (SELECT COALESCE(MAX(BindPort)+1000,15884) FROM ServerBody WHERE ModuleID = @ModuleIdAgentServer)
		INSERT INTO ServerBody (DivisionID,FarmID,ShardID,MachineID,ModuleID,ModuleType,CertifierID,BindPort)
		VALUES (@DivisionId,@FarmId,@ShardId,@MachineId,@ModuleIdAgentServer,0,@FarmManagerId,@AgentServerPort)
		SET @AgentServerId = (SELECT TOP(1) ID FROM ServerBody WHERE MachineID = @MachineId AND ModuleID = @ModuleIdAgentServer)
		-- Link: FarmManager -> AgentServer
		IF NOT EXISTS (SELECT 1 FROM ServerCord WHERE ParentID = @FarmManagerId AND ChildID = @AgentServerId)
			BEGIN
				INSERT INTO ServerCord (ParentID,ChildID,BindType)
				VALUES (@FarmManagerId,@AgentServerId,1)
			END
		-- Link: SR_ShardManager -> AgentServer
		IF NOT EXISTS (SELECT 1 FROM ServerCord WHERE ParentID = @ShardManagerId AND ChildID = @AgentServerId)
			BEGIN
				INSERT INTO ServerCord (ParentID,ChildID,BindType)
				VALUES (@ShardManagerId,@AgentServerId,1)
			END
		-- Link: AgentServer -> Other AgentServer(s)
		INSERT INTO ServerCord (ParentID,ChildID,BindType)
		SELECT @AgentServerId,ID,1 FROM ServerBody WHERE ModuleID = @ModuleIdAgentServer AND FarmID = @FarmId AND ShardID = @ShardId AND ID != @AgentServerId AND ID NOT IN (SELECT ChildID FROM ServerCord WHERE ParentID = @AgentServerId)
		-- Link: SR_GameServer(s) -> AgentServer
		INSERT INTO ServerCord (ParentID,ChildID,BindType)
		SELECT ID,@AgentServerId,1 FROM ServerBody WHERE ModuleID = @ModuleIdGameServer AND FarmID = @FarmId AND ShardID = @ShardId AND ID NOT IN (SELECT ParentID FROM ServerCord WHERE ChildID = @AgentServerId)
	END