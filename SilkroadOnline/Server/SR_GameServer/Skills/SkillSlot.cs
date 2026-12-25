namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The places of the parsed skill parameters (SKILLPTR_*, SkillGlobal.h): the offsets in RefSkill of
/// the pointers sub_587630 sets, from 0x230. A place names a code of the skill's Param2 .. Param50
/// (efr1 .. 3 by the first value of 'efr', setv / reqi five places each, GET_ the second value of
/// 'getv'); <see cref="SkillParams"/> reads the values a place points at.
/// </summary>
public static class SkillSlot
{
    /// <summary>SKILLPTR_att.</summary>
    public const int Att = 0x230;
    /// <summary>SKILLPTR_pdmg.</summary>
    public const int Pdmg = 0x234;
    /// <summary>SKILLPTR_pdm2.</summary>
    public const int Pdm2 = 0x238;
    /// <summary>SKILLPTR_ko.</summary>
    public const int Ko = 0x23C;
    /// <summary>SKILLPTR_da.</summary>
    public const int Da = 0x240;
    /// <summary>SKILLPTR_cr.</summary>
    public const int Cr = 0x244;
    /// <summary>SKILLPTR_ck.</summary>
    public const int Ck = 0x248;
    /// <summary>SKILLPTR_hr.</summary>
    public const int Hr = 0x24C;
    /// <summary>SKILLPTR_ru.</summary>
    public const int Ru = 0x250;
    /// <summary>SKILLPTR_kb.</summary>
    public const int Kb = 0x254;
    /// <summary>SKILLPTR_saps.</summary>
    public const int Saps = 0x258;
    /// <summary>SKILLPTR_defp.</summary>
    public const int Defp = 0x25C;
    /// <summary>SKILLPTR_defr.</summary>
    public const int Defr = 0x260;
    /// <summary>SKILLPTR_spda.</summary>
    public const int Spda = 0x264;
    /// <summary>SKILLPTR_ar.</summary>
    public const int Ar = 0x268;
    /// <summary>SKILLPTR_dar.</summary>
    public const int Dar = 0x26C;
    /// <summary>SKILLPTR_odar.</summary>
    public const int Odar = 0x270;
    /// <summary>SKILLPTR_ao.</summary>
    public const int Ao = 0x274;
    /// <summary>SKILLPTR_br.</summary>
    public const int Br = 0x278;
    /// <summary>SKILLPTR_er.</summary>
    public const int Er = 0x27C;
    /// <summary>SKILLPTR_dura.</summary>
    public const int Dura = 0x280;
    /// <summary>SKILLPTR_onff.</summary>
    public const int Onff = 0x284;
    /// <summary>SKILLPTR_mc.</summary>
    public const int Mc = 0x288;
    /// <summary>SKILLPTR_efr1.</summary>
    public const int Efr1 = 0x28C;
    /// <summary>SKILLPTR_efr2.</summary>
    public const int Efr2 = 0x290;
    /// <summary>SKILLPTR_efr3.</summary>
    public const int Efr3 = 0x294;
    /// <summary>SKILLPTR_eshp.</summary>
    public const int Eshp = 0x298;
    /// <summary>SKILLPTR_esht.</summary>
    public const int Esht = 0x29C;
    /// <summary>SKILLPTR_cnsm.</summary>
    public const int Cnsm = 0x2A0;
    /// <summary>SKILLPTR_rhru.</summary>
    public const int Rhru = 0x2A4;
    /// <summary>SKILLPTR_dcmp.</summary>
    public const int Dcmp = 0x2A8;
    /// <summary>SKILLPTR_hpi.</summary>
    public const int Hpi = 0x2AC;
    /// <summary>SKILLPTR_mpi.</summary>
    public const int Mpi = 0x2B0;
    /// <summary>SKILLPTR_pw.</summary>
    public const int Pw = 0x2B4;
    /// <summary>SKILLPTR_hste.</summary>
    public const int Hste = 0x2B8;
    /// <summary>SKILLPTR_hst2.</summary>
    public const int Hst2 = 0x2BC;
    /// <summary>SKILLPTR_hst3.</summary>
    public const int Hst3 = 0x2C0;
    /// <summary>SKILLPTR_tctc.</summary>
    public const int Tctc = 0x2C4;
    /// <summary>SKILLPTR_hitm.</summary>
    public const int Hitm = 0x2C8;
    /// <summary>SKILLPTR_rpkt.</summary>
    public const int Rpkt = 0x2CC;
    /// <summary>SKILLPTR_irgc.</summary>
    public const int Irgc = 0x2D0;
    /// <summary>SKILLPTR_apru.</summary>
    public const int Apru = 0x2D4;
    /// <summary>SKILLPTR_apau.</summary>
    public const int Apau = 0x2D8;
    /// <summary>SKILLPTR_terd.</summary>
    public const int Terd = 0x2DC;
    /// <summary>SKILLPTR_thrd.</summary>
    public const int Thrd = 0x2E0;
    /// <summary>SKILLPTR_tpdd.</summary>
    public const int Tpdd = 0x2E4;
    /// <summary>SKILLPTR_tpad.</summary>
    public const int Tpad = 0x2E8;
    /// <summary>SKILLPTR_tele.</summary>
    public const int Tele = 0x2EC;
    /// <summary>SKILLPTR_tel2.</summary>
    public const int Tel2 = 0x2F0;
    /// <summary>SKILLPTR_tel3.</summary>
    public const int Tel3 = 0x2F4;
    /// <summary>SKILLPTR_bgra.</summary>
    public const int Bgra = 0x2F8;
    /// <summary>SKILLPTR_reat.</summary>
    public const int Reat = 0x2FC;
    /// <summary>SKILLPTR_real.</summary>
    public const int Real = 0x300;
    /// <summary>SKILLPTR_pola.</summary>
    public const int Pola = 0x304;
    /// <summary>SKILLPTR_summ.</summary>
    public const int Summ = 0x308;
    /// <summary>SKILLPTR_fz.</summary>
    public const int Fz = 0x30C;
    /// <summary>SKILLPTR_fb.</summary>
    public const int Fb = 0x310;
    /// <summary>SKILLPTR_es.</summary>
    public const int Es = 0x314;
    /// <summary>SKILLPTR_bu.</summary>
    public const int Bu = 0x318;
    /// <summary>SKILLPTR_ps.</summary>
    public const int Ps = 0x31C;
    /// <summary>SKILLPTR_zb.</summary>
    public const int Zb = 0x320;
    /// <summary>SKILLPTR_heal.</summary>
    public const int Heal = 0x324;
    /// <summary>SKILLPTR_mwhh.</summary>
    public const int Mwhh = 0x328;
    /// <summary>SKILLPTR_mwmh.</summary>
    public const int Mwmh = 0x32C;
    /// <summary>SKILLPTR_resu.</summary>
    public const int Resu = 0x330;
    /// <summary>SKILLPTR_cura.</summary>
    public const int Cura = 0x334;
    /// <summary>SKILLPTR_pmhp.</summary>
    public const int Pmhp = 0x338;
    /// <summary>SKILLPTR_pmmp.</summary>
    public const int Pmmp = 0x33C;
    /// <summary>SKILLPTR_pmdg.</summary>
    public const int Pmdg = 0x340;
    /// <summary>SKILLPTR_pmdp.</summary>
    public const int Pmdp = 0x344;
    /// <summary>SKILLPTR_php1.</summary>
    public const int Php1 = 0x348;
    /// <summary>SKILLPTR_pmp1.</summary>
    public const int Pmp1 = 0x34C;
    /// <summary>SKILLPTR_pao.</summary>
    public const int Pao = 0x350;
    /// <summary>SKILLPTR_ssou.</summary>
    public const int Ssou = 0x354;
    /// <summary>SKILLPTR_cbuf.</summary>
    public const int Cbuf = 0x358;
    /// <summary>SKILLPTR_nbuf.</summary>
    public const int Nbuf = 0x35C;
    /// <summary>SKILLPTR_bbuf.</summary>
    public const int Bbuf = 0x360;
    /// <summary>SKILLPTR_pcdu.</summary>
    public const int Pcdu = 0x364;
    /// <summary>SKILLPTR_chcr.</summary>
    public const int Chcr = 0x368;
    /// <summary>SKILLPTR_cmcr.</summary>
    public const int Cmcr = 0x36C;
    /// <summary>SKILLPTR_lnks.</summary>
    public const int Lnks = 0x370;
    /// <summary>SKILLPTR_lks2.</summary>
    public const int Lks2 = 0x374;
    /// <summary>SKILLPTR_lkcp.</summary>
    public const int Lkcp = 0x378;
    /// <summary>SKILLPTR_ovl2.</summary>
    public const int Ovl2 = 0x37C;
    /// <summary>SKILLPTR_scls.</summary>
    public const int Scls = 0x380;
    /// <summary>SKILLPTR_puls.</summary>
    public const int Puls = 0x384;
    /// <summary>SKILLPTR_setv.</summary>
    public const int Setv = 0x388;
    /// <summary>SKILLPTR_reqc.</summary>
    public const int Reqc = 0x39C;
    /// <summary>SKILLPTR_reqi.</summary>
    public const int Reqi = 0x3A0;
    /// <summary>SKILLPTR_reqn.</summary>
    public const int Reqn = 0x3B4;
    /// <summary>SKILLPTR_reqa.</summary>
    public const int Reqa = 0x3B8;
    /// <summary>SKILLPTR_atca.</summary>
    public const int Atca = 0x3BC;
    /// <summary>SKILLPTR_pwtt.</summary>
    public const int Pwtt = 0x3C0;
    /// <summary>SKILLPTR_mwtt.</summary>
    public const int Mwtt = 0x3C4;
    /// <summary>SKILLPTR_tant.</summary>
    public const int Tant = 0x3C8;
    /// <summary>SKILLPTR_tnt2.</summary>
    public const int Tnt2 = 0x3CC;
    /// <summary>SKILLPTR_dtnt.</summary>
    public const int Dtnt = 0x3D0;
    /// <summary>SKILLPTR_pwdt.</summary>
    public const int Pwdt = 0x3D4;
    /// <summary>SKILLPTR_mwdt.</summary>
    public const int Mwdt = 0x3D8;
    /// <summary>SKILLPTR_dmgt.</summary>
    public const int Dmgt = 0x3DC;
    /// <summary>SKILLPTR_lkdh.</summary>
    public const int Lkdh = 0x3E0;
    /// <summary>SKILLPTR_dru.</summary>
    public const int Dru = 0x3E4;
    /// <summary>SKILLPTR_dru2.</summary>
    public const int Dru2 = 0x3E8;
    /// <summary>SKILLPTR_expi.</summary>
    public const int Expi = 0x3EC;
    /// <summary>SKILLPTR_stri.</summary>
    public const int Stri = 0x3F0;
    /// <summary>SKILLPTR_inti.</summary>
    public const int Inti = 0x3F4;
    /// <summary>SKILLPTR_abir.</summary>
    public const int Abir = 0x3F8;
    /// <summary>SKILLPTR_tkss.</summary>
    public const int Tkss = 0x3FC;
    /// <summary>SKILLPTR_lfst.</summary>
    public const int Lfst = 0x400;
    /// <summary>SKILLPTR_mwhs.</summary>
    public const int Mwhs = 0x404;
    /// <summary>SKILLPTR_tran.</summary>
    public const int Tran = 0x408;
    /// <summary>SKILLPTR_curt.</summary>
    public const int Curt = 0x40C;
    /// <summary>SKILLPTR_curl.</summary>
    public const int Curl = 0x410;
    /// <summary>SKILLPTR_rcur.</summary>
    public const int Rcur = 0x414;
    /// <summary>SKILLPTR_dmgr.</summary>
    public const int Dmgr = 0x418;
    /// <summary>SKILLPTR_abnb.</summary>
    public const int Abnb = 0x41C;
    /// <summary>SKILLPTR_dtt.</summary>
    public const int Dtt = 0x420;
    /// <summary>SKILLPTR_dttp.</summary>
    public const int Dttp = 0x424;
    /// <summary>SKILLPTR_hide.</summary>
    public const int Hide = 0x428;
    /// <summary>SKILLPTR_dcri.</summary>
    public const int Dcri = 0x42C;
    /// <summary>SKILLPTR_se.</summary>
    public const int Se = 0x430;
    /// <summary>SKILLPTR_rt.</summary>
    public const int Rt = 0x434;
    /// <summary>SKILLPTR_sl.</summary>
    public const int Sl = 0x438;
    /// <summary>SKILLPTR_fe.</summary>
    public const int Fe = 0x43C;
    /// <summary>SKILLPTR_my.</summary>
    public const int My = 0x440;
    /// <summary>SKILLPTR_bl.</summary>
    public const int Bl = 0x444;
    /// <summary>SKILLPTR_stns.</summary>
    public const int Stns = 0x448;
    /// <summary>SKILLPTR_dn.</summary>
    public const int Dn = 0x44C;
    /// <summary>SKILLPTR_st.</summary>
    public const int St = 0x450;
    /// <summary>SKILLPTR_ds.</summary>
    public const int Ds = 0x454;
    /// <summary>SKILLPTR_ca.</summary>
    public const int Ca = 0x458;
    /// <summary>SKILLPTR_cssr.</summary>
    public const int Cssr = 0x45C;
    /// <summary>SKILLPTR_csit.</summary>
    public const int Csit = 0x460;
    /// <summary>SKILLPTR_cspd.</summary>
    public const int Cspd = 0x464;
    /// <summary>SKILLPTR_csmd.</summary>
    public const int Csmd = 0x468;
    /// <summary>SKILLPTR_cshp.</summary>
    public const int Cshp = 0x46C;
    /// <summary>SKILLPTR_csmp.</summary>
    public const int Csmp = 0x470;
    /// <summary>SKILLPTR_tb.</summary>
    public const int Tb = 0x474;
    /// <summary>SKILLPTR_lkdr.</summary>
    public const int Lkdr = 0x478;
    /// <summary>SKILLPTR_lkag.</summary>
    public const int Lkag = 0x47C;
    /// <summary>SKILLPTR_lkdd.</summary>
    public const int Lkdd = 0x480;
    /// <summary>SKILLPTR_thld.</summary>
    public const int Thld = 0x484;
    /// <summary>SKILLPTR_tcmd.</summary>
    public const int Tcmd = 0x488;
    /// <summary>SKILLPTR_hntp.</summary>
    public const int Hntp = 0x48C;
    /// <summary>SKILLPTR_skc.</summary>
    public const int Skc = 0x490;
    /// <summary>SKILLPTR_slcc.</summary>
    public const int Slcc = 0x494;
    /// <summary>SKILLPTR_pchr.</summary>
    public const int Pchr = 0x498;
    /// <summary>SKILLPTR_qest.</summary>
    public const int Qest = 0x49C;
    /// <summary>SKILLPTR_trap.</summary>
    public const int Trap = 0x4A0;
    /// <summary>SKILLPTR_msch.</summary>
    public const int Msch = 0x4A4;
    /// <summary>SKILLPTR_mcap.</summary>
    public const int Mcap = 0x4A8;
    /// <summary>SKILLPTR_rmut.</summary>
    public const int Rmut = 0x4AC;
    /// <summary>SKILLPTR_efta.</summary>
    public const int Efta = 0x4B0;
    /// <summary>SKILLPTR_alcu.</summary>
    public const int Alcu = 0x4B4;
    /// <summary>SKILLPTR_luck.</summary>
    public const int Luck = 0x4B8;
    /// <summary>SKILLPTR_mstc.</summary>
    public const int Mstc = 0x4BC;
    /// <summary>SKILLPTR_mscc.</summary>
    public const int Mscc = 0x4C0;
    /// <summary>SKILLPTR_msid.</summary>
    public const int Msid = 0x4C4;
    /// <summary>SKILLPTR_gdr.</summary>
    public const int Gdr = 0x4C8;
    /// <summary>SKILLPTR_dgmp.</summary>
    public const int Dgmp = 0x4CC;
    /// <summary>SKILLPTR_hwir.</summary>
    public const int Hwir = 0x4D0;
    /// <summary>SKILLPTR_GET_E1SA.</summary>
    public const int GetE1SA = 0x4D4;
    /// <summary>SKILLPTR_GET_E2SA.</summary>
    public const int GetE2SA = 0x4D8;
    /// <summary>SKILLPTR_GET_E2AA.</summary>
    public const int GetE2AA = 0x4DC;
    /// <summary>SKILLPTR_GET_E2AH.</summary>
    public const int GetE2AH = 0x4E0;
    /// <summary>SKILLPTR_GET_WIMD.</summary>
    public const int GetWIMD = 0x4E4;
    /// <summary>SKILLPTR_GET_WIRU.</summary>
    public const int GetWIRU = 0x4E8;
    /// <summary>SKILLPTR_GET_EAAT.</summary>
    public const int GetEAAT = 0x4EC;
    /// <summary>SKILLPTR_GET_COAT.</summary>
    public const int GetCOAT = 0x4F0;
    /// <summary>SKILLPTR_GET_FIAT.</summary>
    public const int GetFIAT = 0x4F4;
    /// <summary>SKILLPTR_GET_LIAT.</summary>
    public const int GetLIAT = 0x4F8;
    /// <summary>SKILLPTR_GET_RPDU.</summary>
    public const int GetRPDU = 0x500;
    /// <summary>SKILLPTR_GET_RPTU.</summary>
    public const int GetRPTU = 0x504;
    /// <summary>SKILLPTR_GET_RPBU.</summary>
    public const int GetRPBU = 0x508;
    /// <summary>SKILLPTR_GET_CBRA.</summary>
    public const int GetCBRA = 0x50C;
    /// <summary>SKILLPTR_GET_CBAT.</summary>
    public const int GetCBAT = 0x510;
    /// <summary>SKILLPTR_GET_STSP.</summary>
    public const int GetSTSP = 0x514;
    /// <summary>SKILLPTR_GET_STDU.</summary>
    public const int GetSTDU = 0x518;
    /// <summary>SKILLPTR_GET_DGAT.</summary>
    public const int GetDGAT = 0x51C;
    /// <summary>SKILLPTR_GET_DGHR.</summary>
    public const int GetDGHR = 0x520;
    /// <summary>SKILLPTR_GET_DGAA.</summary>
    public const int GetDGAA = 0x524;
    /// <summary>SKILLPTR_GET_DTAT.</summary>
    public const int GetDTAT = 0x528;
    /// <summary>SKILLPTR_GET_DTDR.</summary>
    public const int GetDTDR = 0x52C;
    /// <summary>SKILLPTR_GET_BLAT.</summary>
    public const int GetBLAT = 0x530;
    /// <summary>SKILLPTR_GET_BSHP.</summary>
    public const int GetBSHP = 0x534;
    /// <summary>SKILLPTR_GET_SAAA.</summary>
    public const int GetSAAA = 0x538;
    /// <summary>SKILLPTR_GET_TRAA.</summary>
    public const int GetTRAA = 0x53C;
    /// <summary>SKILLPTR_GET_MUAT.</summary>
    public const int GetMUAT = 0x540;
    /// <summary>SKILLPTR_GET_MUER.</summary>
    public const int GetMUER = 0x544;
    /// <summary>SKILLPTR_GET_MUCR.</summary>
    public const int GetMUCR = 0x548;
    /// <summary>SKILLPTR_GET_DSER.</summary>
    public const int GetDSER = 0x54C;
    /// <summary>SKILLPTR_GET_DSCR.</summary>
    public const int GetDSCR = 0x550;
    /// <summary>SKILLPTR_GET_BDMD.</summary>
    public const int GetBDMD = 0x554;
    /// <summary>SKILLPTR_GET_HLRU.</summary>
    public const int GetHLRU = 0x558;
    /// <summary>SKILLPTR_GET_HLMD.</summary>
    public const int GetHLMD = 0x55C;
    /// <summary>SKILLPTR_GET_HLAT.</summary>
    public const int GetHLAT = 0x560;
    /// <summary>SKILLPTR_GET_HLFS.</summary>
    public const int GetHLFS = 0x564;
    /// <summary>SKILLPTR_GET_HLMI.</summary>
    public const int GetHLMI = 0x568;
    /// <summary>SKILLPTR_GET_HLBP.</summary>
    public const int GetHLBP = 0x56C;
    /// <summary>SKILLPTR_GET_HLSM.</summary>
    public const int GetHLSM = 0x570;
    /// <summary>SKILLPTR_GET_MAAT.</summary>
    public const int GetMAAT = 0x574;
    /// <summary>SKILLPTR_fitp.</summary>
    public const int Fitp = 0x578;
    /// <summary>SKILLPTR_mom.</summary>
    public const int Mom = 0x57C;
    /// <summary>SKILLPTR_expu.</summary>
    public const int Expu = 0x580;
    /// <summary>SKILLPTR_spi.</summary>
    public const int Spi = 0x584;
    /// <summary>SKILLPTR_hwit.</summary>
    public const int Hwit = 0x588;
    /// <summary>SKILLPTR_bldr.</summary>
    public const int Bldr = 0x58C;
    /// <summary>SKILLPTR_msr.</summary>
    public const int Msr = 0x590;
    /// <summary>SKILLPTR_nmf.</summary>
    public const int Nmf = 0x594;
    /// <summary>SKILLPTR_nmh.</summary>
    public const int Nmh = 0x598;
}
