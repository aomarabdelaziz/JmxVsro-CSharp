USE SRO_CERTIFICATION

-- Check ports you have to open at firewall to make your server public
SELECT * FROM ServerBody
JOIN Module ON ServerBody.ModuleID = Module.ID
WHERE Module.Name LIKE '%Gateway%' OR Module.Name LIKE '%Agent%' OR Module.Name LIKE '%Download%'