<?xml version="1.0"?>
<!-- DeepCarve for CorelDRAW, LOCKED (branch convention-trial): adds only Window > Dockers > DeepCarve Orders (the prompt).
     Put in place of UserUI.xslt by a removal; a restore puts the normal one back. -->
<xsl:stylesheet version="1.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:frmwrk="Corel Framework Data"
                exclude-result-prefixes="frmwrk">
  <xsl:output method="xml" encoding="UTF-8" indent="yes"/>

  <frmwrk:uiconfig>
    <frmwrk:compositeNode xPath="/uiConfig/commandBars/commandBarData[@guid='3eaa9bbe-28fd-4672-9128-02974ee96332']"/>
  </frmwrk:uiconfig>

  <xsl:template match="node()|@*">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
    </xsl:copy>
  </xsl:template>

  <xsl:template match="commandBarData[@guid='3eaa9bbe-28fd-4672-9128-02974ee96332']/menu">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <xsl:if test="not(./item[@guidRef='fe84c719-73a6-4d0b-9c73-479431f21393'])">
        <item guidRef="fe84c719-73a6-4d0b-9c73-479431f21393"/>
      </xsl:if>
    </xsl:copy>
  </xsl:template>
</xsl:stylesheet>
