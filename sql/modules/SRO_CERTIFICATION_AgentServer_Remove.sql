-- Your AgentServer settings
DECLARE @IP VARCHAR(16) = '192.168.2.121'



-- Some default variables to reduce complexity
USE SRO_CERTIFICATION
DECLARE @DivisionId TINYINT = 22
DECLARE @FarmId TINYINT = 20
DECLARE @ShardId TINYINT = 3
-- Check Machine IP exists
DECLARE @MachineId INT = (SELECT TOP(1) ID FROM ServerMachine WHERE DivisionID = @DivisionId AND (PublicIP = @IP OR PrivateIP = @IP))
IF (@MachineId IS NOT NULL)
	BEGIN
		DECLARE @AgentServerServerId SMALLINT = (SELECT TOP(1) ServerBody.ID FROM ServerBody JOIN Module ON Module.ID = ModuleID WHERE MachineID = @MachineId AND FarmID = @FarmId AND ShardID = @ShardId AND Module.Name = 'AgentServer')
		-- Remove AgentServer links and module
		DELETE ServerCord FROM ServerCord WHERE ParentID = @AgentServerServerId OR ChildID = @AgentServerServerId
		DELETE ServerBody FROM ServerBody WHERE ID = @AgentServerServerId
		-- Remove MachineManager if is not working with any other module
		DECLARE @MachineManagerId SMALLINT = (SELECT TOP(1) ServerBody.ID FROM ServerBody JOIN Module ON Module.ID = ModuleID WHERE MachineID = @MachineId AND Module.Name = 'MachineManager')
		IF NOT EXISTS (SELECT 1 FROM ServerBody WHERE MachineID = @MachineId AND ID != @MachineManagerId)
			BEGIN
				-- Remove MachineManager links, module and ip
				DELETE ServerCord FROM ServerCord WHERE ChildID = @MachineManagerId
				DELETE ServerBody FROM ServerBody WHERE ID = @MachineManagerId
				DELETE ServerMachine FROM ServerMachine WHERE ID = @MachineId
			END
	END
